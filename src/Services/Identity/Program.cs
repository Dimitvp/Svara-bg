using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using MassTransit;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Svara.Identity;
using Svara.Identity.Application;
using Svara.Identity.Application.Registration;
using Svara.Identity.Application.Services;
using Svara.Identity.Data;
using Svara.Identity.Infrastructure;
using Svara.Identity.Infrastructure.Messaging;
using Svara.Shared.Infrastructure.Logging;
using Svara.Shared.Infrastructure.Security;
using Svara.Shared.IntegrationEvents;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Identity").CreateLogger();
builder.Host.UseSerilog();

// SEC-H2: the internal chip API is a money-moving endpoint. Refuse to start in non-Development
// with a missing or well-known-default key, so production can never ship the committed dev value.
if (!builder.Environment.IsDevelopment())
{
    var internalKey = builder.Configuration["Identity:InternalApiKey"];
    if (string.IsNullOrEmpty(internalKey) || internalKey == "svara-internal-key-dev")
        throw new InvalidOperationException(
            "Identity:InternalApiKey must be configured with a non-default secret in non-Development environments.");

    // SEC-M5: the seeded admin account grants full control — never let production ship the
    // committed default password.
    if (builder.Configuration["Admin:Password"] == "Change-me-1!")
        throw new InvalidOperationException(
            "Admin:Password must be changed from the default in non-Development environments.");
}

builder.Services.AddControllers();
builder.Services.AddRazorPages();
builder.Services.AddOpenApi();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];
builder.Services.AddCors(options => options.AddPolicy("SvaraSpa", policy =>
    policy.WithOrigins(allowedOrigins)
          .AllowAnyMethod()
          .AllowAnyHeader()
          .AllowCredentials()));

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"));
    options.UseOpenIddict();
});

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequireDigit           = true;
        options.Password.RequiredLength         = 10;
        options.Password.RequireUppercase       = true;
        options.Password.RequireNonAlphanumeric = true;
        options.SignIn.RequireConfirmedAccount  = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan  = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers      = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<BulgarianIdentityErrorDescriber>();

// Route the cookie challenge to the Razor Page login (/account/sign-in).
// The API endpoint POST /account/login is separate and keeps its own route.
builder.Services.ConfigureApplicationCookie(options =>
    options.LoginPath = "/account/sign-in");

builder.Services.AddOpenIddict()
    .AddCore(options => options
        .UseEntityFrameworkCore()
        .UseDbContext<ApplicationDbContext>())
    .AddServer(options =>
    {
        options.SetAuthorizationEndpointUris("/connect/authorize")
               .SetTokenEndpointUris("/connect/token")
               .SetUserinfoEndpointUris("/connect/userinfo")
               .SetLogoutEndpointUris("/connect/logout");

        // Pin the issuer to the internal Docker hostname so tokens carry a stable
        // "iss" claim regardless of which Host header nginx forwards.
        // Game/Stats validate with Authority=http://identity:8080 — must match.
        options.SetIssuer(new Uri("http://identity:8080/"));

        options.AllowAuthorizationCodeFlow()
               .RequireProofKeyForCodeExchange();
        options.AllowRefreshTokenFlow();

        // Resource servers (Game, Stats) validate tokens with standard JwtBearer,
        // which cannot parse OpenIddict's encrypted tokens. Disable encryption so
        // access tokens are plain signed JWTs readable by any standard JWT library.
        options.DisableAccessTokenEncryption();

        options.RegisterScopes(
            OpenIddict.Abstractions.OpenIddictConstants.Scopes.OpenId,
            OpenIddict.Abstractions.OpenIddictConstants.Scopes.Email,
            OpenIddict.Abstractions.OpenIddictConstants.Scopes.Profile,
            OpenIddict.Abstractions.OpenIddictConstants.Scopes.OfflineAccess,
            "game",
            "stats",
            "chat");

        // 15-minute access tokens — short-lived to minimise the window after session revocation.
        options.SetAccessTokenLifetime(TimeSpan.FromMinutes(15));
        options.SetRefreshTokenLifetime(TimeSpan.FromDays(7));

        if (builder.Environment.IsDevelopment())
        {
            // AddDevelopmentEncryptionCertificate / AddDevelopmentSigningCertificate are ephemeral —
            // they regenerate on every process restart, invalidating all stored refresh tokens.
            // Instead, generate real self-signed certs once and persist them in the data-protection
            // volume (/root/.aspnet) so they survive container rebuilds.
            var oidcCertsDir = "/root/.aspnet/openiddict";
            Directory.CreateDirectory(oidcCertsDir);
            options.AddEncryptionCertificate(
                       LoadOrCreateDevCert(Path.Combine(oidcCertsDir, "dev-enc.pfx"), "Svara Dev Encryption", forEncryption: true))
                   .AddSigningCertificate(
                       LoadOrCreateDevCert(Path.Combine(oidcCertsDir, "dev-sig.pfx"), "Svara Dev Signing", forEncryption: false));
        }
        else
        {
            var encCertPath = builder.Configuration["OpenIddict:EncryptionCertPath"]
                ?? throw new InvalidOperationException(
                    "OpenIddict:EncryptionCertPath must be configured in non-Development environments.");
            var sigCertPath = builder.Configuration["OpenIddict:SigningCertPath"]
                ?? throw new InvalidOperationException(
                    "OpenIddict:SigningCertPath must be configured in non-Development environments.");
            var encCertPass = builder.Configuration["OpenIddict:EncryptionCertPassword"] ?? string.Empty;
            var sigCertPass = builder.Configuration["OpenIddict:SigningCertPassword"] ?? string.Empty;

            options.AddEncryptionCertificate(
                        System.Security.Cryptography.X509Certificates.X509CertificateLoader
                            .LoadPkcs12FromFile(encCertPath, encCertPass))
                   .AddSigningCertificate(
                        System.Security.Cryptography.X509Certificates.X509CertificateLoader
                            .LoadPkcs12FromFile(sigCertPath, sigCertPass));
        }

        // Password grant — server-level support is always on; access is gated by which clients
        // have the permission. svara-dev-cli (the only password-grant client) is only seeded
        // in Development — see DataSeeder.SeedDevCliClientAsync.
        options.AllowPasswordFlow();
        options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(eb =>
            eb.UseScopedHandler<PasswordGrantHandler>());

        // Guest grant — lets a visitor play without registering. Only svara-spa has the
        // permission (DataSeeder); the /connect/token IP rate limiter below already covers it.
        options.AllowCustomFlow(GuestGrantHandler.GrantType);
        options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(eb =>
            eb.UseScopedHandler<GuestGrantHandler>());
        options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(eb =>
            eb.UseScopedHandler<GuestActivityHandler>());

        options.UseAspNetCore()
               .EnableAuthorizationEndpointPassthrough()
               .EnableLogoutEndpointPassthrough()
               .EnableUserinfoEndpointPassthrough()
               .EnableStatusCodePagesIntegration()
               // Needed in every environment, not just Development: real external traffic is
               // already HTTPS-only end to end (nginx terminates TLS and is the only thing that
               // can reach these loopback-bound backend ports — SEC-H3), but Game/Stats/Chat also
               // call Identity's OIDC endpoints directly container-to-container (e.g. fetching
               // /.well-known/openid-configuration to validate JWTs) over plain HTTP on the
               // isolated Docker network, with no forwarded-proto header at all since that traffic
               // never goes through nginx. Without this, OpenIddict rejects those internal calls
               // with "This server only accepts HTTPS requests", metadata discovery fails, and
               // token validation intermittently breaks — observed live: users got logged out
               // seconds after a successful login once the cached OIDC metadata expired.
               .DisableTransportSecurityRequirement();
    })
    .AddValidation(options =>
    {
        options.UseLocalServer();
        options.UseAspNetCore();
    });

builder.Services.AddHostedService<MigrationHostedService>();
builder.Services.AddHostedService<DailyReplenishmentJob>();
builder.Services.AddHostedService<GuestAccountCleanupJob>();
builder.Services.AddScoped<GuestAccountCleaner>();

builder.Services.Configure<BotAccountsOptions>(
    builder.Configuration.GetSection(BotAccountsOptions.SectionName));
builder.Services.AddScoped<BotAccountSeeder>();

// Game's seat escrow, read so the guest cleanup never deletes a guest who is sitting at a table.
var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrEmpty(redisConnectionString))
{
    // Lazy: connects on first use (the nightly cleanup), never at startup.
    builder.Services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
        StackExchange.Redis.ConnectionMultiplexer.Connect(redisConnectionString));
    builder.Services.AddSingleton<ISeatedPlayerLookup, RedisSeatedPlayerLookup>();
}
else if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<ISeatedPlayerLookup, NoSeatedPlayerLookup>();
}
else
{
    // Without it the cleanup could delete a seated guest, and their table chips with the account.
    throw new InvalidOperationException(
        "Redis:ConnectionString is not configured. It is required outside Development (guest cleanup must see seated players).");
}

builder.Services.AddScoped<IReplenishmentService, ReplenishmentService>();
builder.Services.AddScoped<IStreakService, StreakService>();
builder.Services.AddScoped<IAdminOperationsService, AdminOperationsService>();
builder.Services.AddScoped<PasswordGrantHandler>();
builder.Services.AddScoped<GuestGrantHandler>();
builder.Services.AddScoped<GuestActivityHandler>();
builder.Services.AddSingleton(TimeProvider.System);

// Bot protection for account creation: honeypot, form timing, per-IP cap, Cloudflare Turnstile.
builder.Services.Configure<RegistrationProtectionOptions>(
    builder.Configuration.GetSection(RegistrationProtectionOptions.SectionName));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<RegistrationFormTokens>();
builder.Services.AddSingleton<RegistrationThrottle>();
builder.Services.AddScoped<RegistrationGuard>();
builder.Services.AddHttpClient<IHumanVerifier, TurnstileVerifier>(client =>
    client.Timeout = TimeSpan.FromSeconds(10));

var statsBaseUrl     = builder.Configuration["Stats:BaseUrl"] ?? "http://stats:8080/";
var statsInternalKey = builder.Configuration["Stats:InternalApiKey"];
builder.Services.AddHttpClient<IPlayerActivityProvider, StatsPlayerActivityProvider>(client =>
{
    client.BaseAddress = new Uri(statsBaseUrl);
    if (!string.IsNullOrEmpty(statsInternalKey))
        client.DefaultRequestHeaders.Add(
            Svara.Shared.Infrastructure.Security.InternalApiKey.HeaderName, statsInternalKey);
});

var chatBaseUrl     = builder.Configuration["Chat:BaseUrl"] ?? "http://chat:8080/";
var chatInternalKey = builder.Configuration["Chat:InternalApiKey"];
builder.Services.AddHttpClient<ISystemMessageSender, ChatSystemMessageClient>(client =>
{
    client.BaseAddress = new Uri(chatBaseUrl);
    if (!string.IsNullOrEmpty(chatInternalKey))
        client.DefaultRequestHeaders.Add(
            Svara.Shared.Infrastructure.Security.InternalApiKey.HeaderName, chatInternalKey);
});

builder.Services.Configure<FileStorageOptions>(
    builder.Configuration.GetSection(FileStorageOptions.SectionName));
builder.Services.AddScoped<IAvatarStorageService, LocalAvatarStorageService>();
builder.Services.AddScoped<UploadAvatarCommandHandler>();

builder.Services.Configure<SmtpOptions>(
    builder.Configuration.GetSection(SmtpOptions.SectionName));
if (builder.Environment.IsDevelopment())
    builder.Services.AddScoped<IEmailSender, LoggingEmailSender>();
else
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();

// Publishes PlayerRegisteredEvent so Stats can create a player row immediately at
// registration, instead of only lazily on that player's first completed round.
var rabbitMqHost = builder.Configuration["RabbitMQ:Host"];
if (!string.IsNullOrEmpty(rabbitMqHost))
{
    builder.Services.AddMassTransit(x =>
    {
        x.UsingRabbitMq((_, cfg) =>
        {
            cfg.Host(rabbitMqHost, builder.Configuration["RabbitMQ:VirtualHost"] ?? "/svara", h =>
            {
                h.Username(builder.Configuration["RabbitMQ:Username"] ?? "guest");
                h.Password(builder.Configuration["RabbitMQ:Password"] ?? "guest");
            });
        });
    });
    builder.Services.AddSingleton<IPlayerRegisteredEventPublisher, PlayerRegisteredEventPublisher>();
}
else
{
    builder.Services.AddSingleton<IPlayerRegisteredEventPublisher, NoOpPlayerRegisteredEventPublisher>();
}

// Per-IP limits. Overridable only so the local Playwright suite (every browser context shares
// one IP) can raise them via docker-compose.e2e.yml — production never sets these keys.
var authPermitLimit         = builder.Configuration.GetValue("RateLimiting:AuthPermitLimit", 10);
var connectTokenPermitLimit = builder.Configuration.GetValue("RateLimiting:ConnectTokenPermitLimit", 5);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("Auth", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = authPermitLimit,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    options.AddPolicy("Contact", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 3,
                Window               = TimeSpan.FromMinutes(10),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    // Per-user limit (falls back to IP for unauthenticated requests)
    options.AddPolicy("AvatarUpload", ctx =>
    {
        var userId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? ctx.User.FindFirstValue("sub")
                  ?? ctx.Connection.RemoteIpAddress?.ToString()
                  ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"avatar:{userId}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 5,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            });
    });
});

builder.Services.AddHealthChecks();

var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation();
        if (!string.IsNullOrEmpty(otlpEndpoint))
            tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
    })
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddPrometheusExporter());

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

// The only thing that ever connects to this container is the host nginx reverse
// proxy, over a loopback-published Docker port. Docker's port-publishing SNATs
// that connection to the bridge gateway IP (not 127.0.0.1), which sits outside
// ForwardedHeadersMiddleware's default trusted-proxy list — so the default
// config would silently ignore nginx's X-Forwarded-Proto and OpenIddict would
// see every request as plain HTTP behind TLS-terminating nginx. Since nginx is
// the only possible source of these headers here (backend ports aren't exposed
// beyond loopback), clearing the known-proxy restriction is safe.
var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
};
forwardedHeadersOptions.KnownIPNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeadersOptions);

app.UseSvaraRequestLogging();

// SEC-06: Identity serves Razor Pages — use browser-friendly CSP, not the strict API policy.
app.UseSecurityHeaders(o => o.ContentSecurityPolicy = SecurityHeadersOptions.BrowserUi);
app.UseHttpsRedirection();

// Users must never see raw OpenIddict/ASP.NET error text (e.g. the plaintext
// "error:invalid_request" body OpenIddict writes directly). UseStatusCodePages
// is what actually activates EnableStatusCodePagesIntegration() above — without
// it that call is a silent no-op. Both re-execute to Pages/Error.cshtml, which
// logs the real detail and renders/returns a friendly message instead.
app.UseExceptionHandler("/error/500");
app.UseStatusCodePagesWithReExecute("/error/{0}");

var connectTokenLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit          = connectTokenPermitLimit,
            Window               = TimeSpan.FromMinutes(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit           = 0
        }));

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/connect/token"))
    {
        using var lease = await connectTokenLimiter.AcquireAsync(ctx);
        if (!lease.IsAcquired)
        {
            ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return;
        }
    }
    await next(ctx);
});

// Serve uploaded avatars from wwwroot/avatars — only image content types allowed.
var avatarOpts = builder.Configuration.GetSection(FileStorageOptions.SectionName).Get<FileStorageOptions>()
    ?? new FileStorageOptions();
var avatarDirectory = Path.IsPathRooted(avatarOpts.AvatarDirectory)
    ? avatarOpts.AvatarDirectory
    : Path.Combine(builder.Environment.ContentRootPath, avatarOpts.AvatarDirectory);
Directory.CreateDirectory(avatarDirectory);

var avatarContentTypes = new FileExtensionContentTypeProvider();
avatarContentTypes.Mappings.Clear();
avatarContentTypes.Mappings[".jpg"]  = "image/jpeg";
avatarContentTypes.Mappings[".jpeg"] = "image/jpeg";
avatarContentTypes.Mappings[".png"]  = "image/png";
avatarContentTypes.Mappings[".webp"] = "image/webp";

app.UseCors("SvaraSpa");

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider          = new PhysicalFileProvider(avatarDirectory),
    RequestPath           = "/avatars",
    ContentTypeProvider   = avatarContentTypes,
    OnPrepareResponse     = ctx =>
        ctx.Context.Response.Headers.ContentDisposition = "inline",
});

// Serve bundled default avatars from a path outside the user-upload volume so they
// are always present and stay current with the image on every deploy.
var defaultsDirectory = Path.Combine(builder.Environment.ContentRootPath, "wwwroot/avatars-defaults");
Directory.CreateDirectory(defaultsDirectory);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider          = new PhysicalFileProvider(defaultsDirectory),
    RequestPath           = "/avatars/defaults",
    ContentTypeProvider   = avatarContentTypes,
    OnPrepareResponse     = ctx =>
        ctx.Context.Response.Headers.ContentDisposition = "inline",
});

app.UseAuthentication();
// Rate limiter after auth so AvatarUpload policy can partition by user ID.
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapRazorPages();

// Internal-only: scraped by Prometheus over the Docker network, never exposed via nginx.
app.MapHealthChecks("/health");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

static X509Certificate2 LoadOrCreateDevCert(string path, string subjectName, bool forEncryption)
{
    if (!File.Exists(path))
    {
        using var rsa = RSA.Create(2048);
        var req  = new CertificateRequest($"CN={subjectName}", rsa,
                       HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(
            forEncryption ? X509KeyUsageFlags.KeyEncipherment : X509KeyUsageFlags.DigitalSignature,
            critical: true));
        var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        File.WriteAllBytes(path, cert.Export(X509ContentType.Pkcs12, ""));
    }
    return X509CertificateLoader.LoadPkcs12FromFile(path, "", X509KeyStorageFlags.EphemeralKeySet);
}

file sealed class NoOpPlayerRegisteredEventPublisher : IPlayerRegisteredEventPublisher
{
    public Task PublishAsync(PlayerRegisteredEvent evt, CancellationToken ct = default)
        => Task.CompletedTask;
}

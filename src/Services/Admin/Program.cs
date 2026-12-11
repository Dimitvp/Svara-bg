using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Svara.Admin.Application.Endpoints;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Services;
using Svara.Admin.Infrastructure.Data;
using Svara.Admin.Infrastructure.Http;
using Svara.Admin.Infrastructure.Repositories;
using Svara.Admin.Infrastructure.Security;
using Svara.Shared.Infrastructure.ErrorHandling;
using Svara.Shared.Infrastructure.Logging;
using Svara.Shared.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Admin").CreateLogger();
builder.Host.UseSerilog();

// This service issues admin sessions and can trigger real bans/chip changes via Identity's
// internal API. Refuse to start in non-Development with a missing or well-known-default secret,
// so a misconfigured production deploy can never ship the committed dev values (same pattern as
// Identity's own SEC-H2 guard for its internal chip API key).
if (!builder.Environment.IsDevelopment())
{
    var configuredSigningKey = builder.Configuration["Admin:JwtSigningKey"];
    if (string.IsNullOrEmpty(configuredSigningKey) || configuredSigningKey == "dev-only-signing-key-not-for-production-use-32bytes+")
        throw new InvalidOperationException(
            "Admin:JwtSigningKey must be configured with a non-default secret in non-Development environments.");

    var accounts = builder.Configuration.GetSection("Admin:Accounts").Get<List<AdminSeedAccount>>() ?? [];
    if (accounts.Any(a => a.Password is "Change-me-1!" or "Change-me-2!"))
        throw new InvalidOperationException(
            "Admin:Accounts passwords must be changed from the defaults in non-Development environments.");
}

builder.Services.AddOpenApi();
builder.Services.AddSvaraProblemDetails();

// Enum values (e.g. SensitiveActionType, DualControlStatus) go over the wire as their names, not
// raw numbers. Matches how they're already stored as strings in Postgres and keeps the admin UI's
// request/response bodies human-readable.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AdminDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<AdminDataSeeder>();
builder.Services.AddHostedService<MigrationHostedService>();

// Data Protection keys must persist across restarts/redeploys: losing them makes every enrolled
// TOTP secret unrecoverable, forcing every admin to re-enroll 2FA. Mounted as a volume in compose.
builder.Services.AddDataProtection()
    .SetApplicationName("Svara.Admin")
    .PersistKeysToFileSystem(new DirectoryInfo(
        builder.Configuration["DataProtection:KeyPath"] ?? "/root/.aspnet/dataprotection"));

builder.Services.AddScoped<IAdminUserRepository, AdminUserRepository>();
builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
builder.Services.AddScoped<IDualControlRequestRepository, DualControlRequestRepository>();
builder.Services.AddScoped<IAdminAuthService, AdminAuthService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IDualControlService, DualControlService>();
builder.Services.AddScoped<IDualControlActionExecutor, DualControlActionExecutor>();
builder.Services.AddScoped<IBotTableSettingRepository, BotTableSettingRepository>();
builder.Services.AddScoped<IBotControlService, BotControlService>();
builder.Services.AddSingleton<ITotpCodeGenerator, TotpCodeGenerator>();
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton(TimeProvider.System);

var identityBaseUrl = builder.Configuration["Identity:InternalBaseUrl"] ?? "http://identity:8080/";
var identityInternalKey = builder.Configuration["Identity:InternalApiKey"];
builder.Services.AddHttpClient<IIdentityAdminClient, IdentityAdminClient>(client =>
{
    client.BaseAddress = new Uri(identityBaseUrl);
    if (!string.IsNullOrEmpty(identityInternalKey))
        client.DefaultRequestHeaders.Add(InternalApiKey.HeaderName, identityInternalKey);
});

// Admin operator accounts are a separate identity plane from Identity/OpenIddict player accounts
// (see AdminUser), so this service validates its own self-issued JWTs rather than an Authority.
var signingKeyValue = builder.Configuration["Admin:JwtSigningKey"]
    ?? throw new InvalidOperationException("Admin:JwtSigningKey is not configured.");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKeyValue));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer           = true,
            ValidIssuer              = "svara-admin",
            ValidateAudience         = true,
            ValidAudience            = "svara-admin",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey         = signingKey,
            ValidateLifetime         = true,
            ClockSkew                = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminSession", policy => policy.RequireClaim("purpose", nameof(AdminTokenPurpose.Session)));

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4201"];
builder.Services.AddCors(options => options.AddPolicy("SvaraAdminUi", policy =>
    policy.WithOrigins(allowedOrigins)
          .AllowAnyMethod()
          .AllowAnyHeader()
          .WithExposedHeaders(DualControlEndpoints.StepUpHeaderName)
          .AllowCredentials()));

builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseSvaraRequestLogging();
app.UseSvaraExceptionHandling();
app.UseSecurityHeaders(o => o.ContentSecurityPolicy = SecurityHeadersOptions.StrictApi);

app.UseHttpsRedirection();
app.UseCors("SvaraAdminUi");
app.UseAuthentication();
app.UseAuthorization();

app.MapAdminAuth();
app.MapDualControl();
app.MapAuditLog();
app.MapPlayerManagement();
app.MapAdminUsers();
app.MapBotControl();

// Loopback-only, reached solely through an SSH tunnel for now (see deploy/monitoring/README.md for
// the equivalent Grafana pattern): no nginx route, no public DNS/TLS. Intentionally easy to swap
// for a public svarcho.svara.bg subdomain later: this app has no baked-in assumption about the
// tunnel, moving to nginx + certbot is a pure infra change.
app.MapHealthChecks("/health");

app.Run();

public partial class Program { }

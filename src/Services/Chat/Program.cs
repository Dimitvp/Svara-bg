using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using StackExchange.Redis;
using Svara.Chat;
using Svara.Chat.Application.Endpoints;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Application.Services;
using Svara.Chat.Hubs;
using Svara.Chat.Infrastructure.Data;
using Svara.Chat.Infrastructure.Repositories;
using Svara.Chat.Infrastructure.Services;
using Svara.Shared.Infrastructure.ErrorHandling;
using Svara.Shared.Infrastructure.Logging;
using Svara.Shared.Infrastructure.RateLimiting;
using Svara.Shared.Infrastructure.Security;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Chat").CreateLogger();
builder.Host.UseSerilog();

builder.Services.AddOpenApi();
builder.Services.AddSvaraProblemDetails();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<ChatDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddHostedService<MigrationHostedService>();

// JWT authentication — token passed as ?access_token=... for SignalR WebSocket connections.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority            = builder.Configuration["Identity:Authority"];
        options.Audience             = "chat-api";
        options.MapInboundClaims     = false;
        // Authority is the internal container-to-container URL (e.g. http://identity:8080),
        // which never leaves the isolated Docker network — TLS is terminated at the edge
        // reverse proxy for external traffic instead. Only require HTTPS metadata if the
        // configured authority itself is an https:// URL.
        options.RequireHttpsMetadata = options.Authority?.StartsWith("https://") ?? true;

        // OpenIddict issues role as the short "role" claim; ASP.NET Core defaults to ClaimTypes.Role (URI).
        // Setting RoleClaimType ensures [Authorize(Roles="Admin")] resolves correctly.
        options.TokenValidationParameters = new TokenValidationParameters
        {
            RoleClaimType = "role",
            NameClaimType = "name",
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/chathub"))
                    context.Token = token;
                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];
builder.Services.AddCors(options => options.AddPolicy("SvaraSpa", policy =>
    policy.WithOrigins(allowedOrigins)
          .AllowAnyMethod()
          .AllowAnyHeader()
          .AllowCredentials()));

builder.Services.AddSingleton<HubActivityLoggingFilter>();
// Per-connection flood guard: generous for a person typing, but caps a script spamming global chat,
// direct messages (each one a database write) or friend notifications.
builder.Services.AddSingleton(new HubRateLimitOptions(
    ChatLimits.HubInvocationsPerWindow, ChatLimits.RateLimitWindow));
builder.Services.AddSingleton<HubRateLimitFilter>();

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .AddHubOptions<ChatHub>(options =>
    {
        options.AddFilter<HubActivityLoggingFilter>();
        options.AddFilter<HubRateLimitFilter>();
    });

builder.Services.AddHttpClient("stats", client =>
{
    var baseUrl     = builder.Configuration["Stats:BaseUrl"] ?? "http://localhost:5003";
    var internalKey = builder.Configuration["Stats:InternalApiKey"];
    client.BaseAddress = new Uri(baseUrl);
    if (!string.IsNullOrEmpty(internalKey))
        client.DefaultRequestHeaders.Add(InternalApiKey.HeaderName, internalKey);
});

// Table chat authorization — Game says who may read and write a table's chat.
var gameInternalBaseUrl = builder.Configuration["Game:InternalBaseUrl"];
var gameInternalApiKey  = builder.Configuration["Game:InternalApiKey"];
if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrEmpty(gameInternalBaseUrl) || string.IsNullOrEmpty(gameInternalApiKey)))
{
    // Fail at startup rather than at the first table-chat join: without these every join and
    // every table message would be refused (table chat fails closed).
    throw new InvalidOperationException(
        "Game:InternalBaseUrl and Game:InternalApiKey are not configured. They are required outside Development.");
}
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<ITableParticipantsProvider, GameTableParticipantsClient>(client =>
{
    client.BaseAddress = new Uri(gameInternalBaseUrl ?? "http://localhost:5002/");
    if (!string.IsNullOrEmpty(gameInternalApiKey))
        client.DefaultRequestHeaders.Add(InternalApiKey.HeaderName, gameInternalApiKey);
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<TableChatMembers>();

builder.Services.AddSingleton<IChatConnectionTracker, ChatConnectionTracker>();
builder.Services.AddScoped<IDirectMessageRepository, DirectMessageRepository>();
builder.Services.AddScoped<IBlockRepository, BlockRepository>();
builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IBlockService, BlockService>();
builder.Services.AddScoped<IFriendshipRepository, FriendshipRepository>();

// Redis-backed message buffer when configured; in-memory fallback for local dev / tests.
var redisConn = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrEmpty(redisConn))
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
        ConnectionMultiplexer.Connect(redisConn));
    builder.Services.AddSingleton<IGlobalMessageBuffer, RedisGlobalMessageBuffer>();
}
else
{
    builder.Services.AddSingleton<IGlobalMessageBuffer, InMemoryGlobalMessageBuffer>();
}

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

app.UseSvaraRequestLogging();
app.UseSvaraExceptionHandling();
app.UseSecurityHeaders();
app.UseHttpsRedirection();
app.UseCors("SvaraSpa");
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<ChatHub>("/chathub").RequireCors("SvaraSpa");
app.MapChatEndpoints();

// Internal-only: scraped by Prometheus over the Docker network, never exposed via nginx.
app.MapHealthChecks("/health");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

public partial class Program { }

using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using StackExchange.Redis;
using Svara.Game.Application.Dtos;
using Svara.Game.Infrastructure;
using Svara.Game.Application.Services;
using Svara.Game.Domain.Services;
using Svara.Game.Hubs;
using Svara.Game.Infrastructure.Messaging;
using Svara.Game.Infrastructure.Redis;
using Svara.Game.Infrastructure.TestHooks;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;
using Svara.Shared.Infrastructure.ErrorHandling;
using Svara.Shared.Infrastructure.Logging;
using Svara.Shared.Infrastructure.RateLimiting;
using Svara.Shared.Infrastructure.Security;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Game").CreateLogger();
builder.Host.UseSerilog();

builder.Services.AddOpenApi();
builder.Services.AddSvaraProblemDetails();

// JWT authentication — validates tokens issued by the Identity service.
// Token is passed as query-string ?access_token=... for SignalR WebSocket connections.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority            = builder.Configuration["Identity:Authority"];
        options.Audience             = "game-api";
        options.MapInboundClaims     = false;
        // Authority is the internal container-to-container URL (e.g. http://identity:8080),
        // which never leaves the isolated Docker network — TLS is terminated at the edge
        // reverse proxy for external traffic instead. Only require HTTPS metadata if the
        // configured authority itself is an https:// URL.
        options.RequireHttpsMetadata = options.Authority?.StartsWith("https://") ?? true;

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/gamehub"))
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

// SEC-03: per-connection rate limiting; LOG-01: structured activity/exception logging
builder.Services.AddSingleton(new HubRateLimitOptions(
    Svara.Game.GameLimits.HubInvocationsPerWindow,
    TimeSpan.FromSeconds(Svara.Game.GameLimits.RateLimitWindowSeconds)));
builder.Services.AddSingleton<HubRateLimitFilter>();
builder.Services.AddSingleton<HubActivityLoggingFilter>();

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .AddHubOptions<GameHub>(options =>
    {
        options.AddFilter<HubActivityLoggingFilter>();
        options.AddFilter<HubRateLimitFilter>();
    });

builder.Services.AddSingleton<IHandScorer, HandScorer>();
// Local end-to-end tests can force a Svarka (random cards otherwise never reliably tie). Development
// only, and only when asked for: nothing below is ever registered in Production.
var testHooksEnabled = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("TestHooks:Enabled");
if (testHooksEnabled)
{
    builder.Services.AddSingleton(sp => new TestHookShowdownService(new ShowdownService(sp.GetRequiredService<IHandScorer>())));
    builder.Services.AddSingleton<IShowdownService>(sp => sp.GetRequiredService<TestHookShowdownService>());
}
else
{
    builder.Services.AddSingleton<IShowdownService, ShowdownService>();
}
builder.Services.AddSingleton<TableManager>();
builder.Services.AddSingleton<ITableManager>(sp =>
    new LoggingTableManagerDecorator(
        sp.GetRequiredService<TableManager>(),
        sp.GetRequiredService<ILogger<LoggingTableManagerDecorator>>()));
builder.Services.AddSingleton<ISvetloOutcomeService, SvetloOutcomeService>();
builder.Services.AddSingleton<IRoundCompletionService, RoundCompletionService>();
builder.Services.AddSingleton<IDisconnectGracePeriodService, DisconnectGracePeriodService>();
builder.Services.AddScoped<IDisconnectTimeoutHandler, DisconnectTimeoutHandler>();
builder.Services.AddSingleton<ITurnTimeoutService, TurnTimeoutService>();
builder.Services.AddScoped<ITurnTimeoutHandler, TurnTimeoutHandler>();
builder.Services.AddSingleton<IBuyInService, BuyInService>();
builder.Services.AddSingleton<ISvarkaContinuationService, SvarkaContinuationService>();
builder.Services.AddSingleton<ISvarkaTimeoutService, SvarkaTimeoutService>();
builder.Services.AddSingleton<ITableBroadcaster, TableBroadcaster>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISeatSessionRecorder, SeatSessionRecorder>();
builder.Services.AddSingleton<ISeatRemovalService, SeatRemovalService>();
builder.Services.AddSingleton<IRoundStarter, RoundStarter>();
builder.Services.AddSingleton<IStartVoteService, StartVoteService>();

builder.Services.AddHostedService<HouseTableSeederService>();
builder.Services.AddHostedService<TableCleanupService>();

// RabbitMQ — publish integration events after each completed round.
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
    builder.Services.AddSingleton<IRoundEventPublisher, RoundEventPublisher>();
}
else
{
    builder.Services.AddSingleton<IRoundEventPublisher, NoOpRoundEventPublisher>();
}

// Redis — one-table-at-a-time session enforcement.
var redisConnStr = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrEmpty(redisConnStr))
{
    // Lazy factory — connection is only established when IConnectionMultiplexer is first resolved.
    // This lets TestWebApplicationFactory replace ISessionService before Redis is ever touched.
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
        ConnectionMultiplexer.Connect(redisConnStr));
    builder.Services.AddSingleton<ISessionService, SessionService>();
    builder.Services.AddSingleton<ISeatEscrowStore, RedisSeatEscrowStore>();
}
else
{
    builder.Services.AddSingleton<ISessionService, NoOpSessionService>();
    builder.Services.AddSingleton<ISeatEscrowStore, InMemorySeatEscrowStore>();
}

// Table chips go back to Identity on leave, on shutdown and after a crash — see ITableSettlementService.
builder.Services.AddSingleton<ITableSettlementService, TableSettlementService>();
builder.Services.AddHostedService<TableSettlementLifecycleService>();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = Svara.Game.GameLimits.HostShutdownTimeout);

// Identity chip sync — updates player balances after each round and on table leave.
var identityInternalBaseUrl = builder.Configuration["Identity:InternalBaseUrl"] ?? "http://identity:8080/";
var identityInternalApiKey  = builder.Configuration["Identity:InternalApiKey"]  ?? "";

if (!string.IsNullOrEmpty(identityInternalApiKey))
{
    builder.Services.AddHttpClient<IIdentityChipsService, IdentityChipsClient>(client =>
    {
        client.BaseAddress = new Uri(identityInternalBaseUrl);
        client.DefaultRequestHeaders.Add("X-Internal-Key", identityInternalApiKey);
        client.Timeout = TimeSpan.FromSeconds(10);
    });
}
else if (builder.Environment.IsDevelopment())
{
    // Local dev without Identity wired up — let buy-ins through rather than blocking play.
    builder.Services.AddSingleton<IIdentityChipsService, NoOpIdentityChipsService>();
}
else
{
    // Fail closed outside Development: a missing key here silently falling back to the
    // NoOp service would mean buy-ins are never actually balance-checked or debited.
    throw new InvalidOperationException(
        "Identity:InternalApiKey is not configured. This is required outside Development.");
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

app.MapGet("/tables", (ITableManager tables) =>
    tables.GetAllTables().Select(TableSummaryDto.From).ToList())
   .RequireAuthorization()
   .RequireCors("SvaraSpa");

// Service-to-service: Chat asks who may read and write a table's chat. Player ids only.
app.MapGroup("/api/internal")
   .RequireInternalApiKey("Game:InternalApiKey")
   .MapGet("/tables/{tableId:guid}/participants", (Guid tableId, ITableManager tables) =>
       tables.FindTable(new TableId(tableId)) is { } table
           ? Results.Ok(new TableParticipantsDto(table.ParticipantIds().Select(p => p.Value.ToString()).ToList()))
           : Results.NotFound());

if (testHooksEnabled)
{
    app.MapGroup("/api/internal/test-hooks")
       .RequireInternalApiKey("Game:InternalApiKey")
       .MapPost("/tables/{tableId:guid}/tie-next-showdown", (Guid tableId, ITableManager tables, TestHookShowdownService hooks) =>
       {
           if (tables.FindTable(new TableId(tableId)) is not { } table) return Results.NotFound();
           hooks.TieNextShowdownOf(table.Seats.Select(s => s.PlayerId));
           return Results.NoContent();
       });
}

app.MapGet("/tables/discover", (string? excludeTableId, ITableManager tables) =>
{
    var result = tables
        .GetAllTables()
        .Where(t =>
            t.Password is null &&
            t.Seats.Count < t.Rules.MaxPlayers &&
            (excludeTableId == null ||
             t.Id.Value.ToString() != excludeTableId))
        .OrderBy(_ => Random.Shared.Next())
        .Take(10)
        .Select(TableDiscoverDto.From)
        .ToList();

    return Results.Ok(result);
})
.RequireAuthorization()
.RequireCors("SvaraSpa");

app.MapHub<GameHub>("/gamehub").RequireCors("SvaraSpa");

// Internal-only: scraped by Prometheus over the Docker network, never exposed via nginx.
app.MapHealthChecks("/health");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

public partial class Program { }

file sealed class NoOpRoundEventPublisher : IRoundEventPublisher
{
    public Task PublishRoundCompletedAsync(
        Svara.Shared.IntegrationEvents.RoundCompletedEvent evt,
        CancellationToken ct = default)
        => Task.CompletedTask;
}

file sealed class NoOpIdentityChipsService : IIdentityChipsService
{
    public Task<ChipCreditResult> AddChipsAsync(PlayerId playerId, decimal delta, CancellationToken ct = default)
        => Task.FromResult(ChipCreditResult.Credited);

    public Task<decimal?> GetChipsAsync(PlayerId playerId, CancellationToken ct = default)
        => Task.FromResult<decimal?>(null);

    // No Identity wired up (local dev without Identity:InternalApiKey) — let buy-ins through
    // rather than blocking local play, matching the pre-existing AddChipsAsync no-op above.
    public Task<ChipDebitResult> TryDebitAsync(PlayerId playerId, decimal amount, string reason, CancellationToken ct = default)
        => Task.FromResult(ChipDebitResult.Success);
}

using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Svara.Shared.Infrastructure.ErrorHandling;
using Svara.Shared.Infrastructure.Logging;
using Svara.Stats.Application.Consumers;
using Svara.Stats.Application.Endpoints;
using Svara.Stats.Application.Leaderboard;
using Svara.Stats.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Stats").CreateLogger();
builder.Host.UseSerilog();

builder.Services.AddOpenApi();
builder.Services.AddSvaraProblemDetails();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<StatsDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddHostedService<MigrationHostedService>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LeaderboardCutoffs>();

// JWT authentication — validates tokens issued by the Identity service.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority            = builder.Configuration["Identity:Authority"];
        options.Audience             = "stats-api";
        options.MapInboundClaims     = false;
        // Authority is the internal container-to-container URL (e.g. http://identity:8080),
        // which never leaves the isolated Docker network — TLS is terminated at the edge
        // reverse proxy for external traffic instead. Only require HTTPS metadata if the
        // configured authority itself is an https:// URL.
        options.RequireHttpsMetadata = options.Authority?.StartsWith("https://") ?? true;
    });
builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];
builder.Services.AddCors(options => options.AddPolicy("SvaraSpa", policy =>
    policy.WithOrigins(allowedOrigins)
          .AllowAnyMethod()
          .AllowAnyHeader()
          .AllowCredentials()));

var rabbitMqHost = builder.Configuration["RabbitMQ:Host"];
if (!string.IsNullOrEmpty(rabbitMqHost))
{
    builder.Services.AddMassTransit(x =>
    {
        x.AddConsumer<RoundCompletedConsumer>();
        x.AddConsumer<PlayerRegisteredConsumer>();
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(rabbitMqHost, builder.Configuration["RabbitMQ:VirtualHost"] ?? "/svara", h =>
            {
                h.Username(builder.Configuration["RabbitMQ:Username"] ?? "guest");
                h.Password(builder.Configuration["RabbitMQ:Password"] ?? "guest");
            });
            cfg.ConfigureEndpoints(context);
        });
    });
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

app.UseHttpsRedirection();
app.UseCors("SvaraSpa");
app.UseAuthentication();
app.UseAuthorization();

app.MapStats();

// Internal-only: scraped by Prometheus over the Docker network, never exposed via nginx.
app.MapHealthChecks("/health");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

public partial class Program { }

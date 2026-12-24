using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Shared.Infrastructure.Logging;

public static class SvaraLoggingConfiguration
{
    /// <summary>
    /// Per-request completion log, with the level driven by the response status rather than
    /// fixed at Information — under the production Warning+ floor, a plain
    /// UseSerilogRequestLogging() would make every 4xx/5xx as invisible as the 200s it's meant
    /// to filter out. 5xx/exceptions -> Error, 4xx -> Warning (both survive the floor), 2xx/3xx
    /// stay at Information (filtered out in production, visible in dev).
    ///
    /// Every completion is also enriched with UserId/IsBot/Ip so this one log line doubles as the
    /// "who hit which endpoint, when" activity trail — no separate per-endpoint logging needed.
    /// Route (the route *pattern*, e.g. "users/{userId}/avatar") is captured alongside the raw
    /// RequestPath so dashboards can group hits by endpoint without exploding into one series
    /// per distinct id in the URL.
    /// </summary>
    public static IApplicationBuilder UseSvaraRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (ctx, _, ex) =>
                ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
                : ctx.Response.StatusCode >= 400               ? LogEventLevel.Warning
                :                                                  LogEventLevel.Information;

            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                diagnosticContext.Set("UserId", httpContext.User.GetSubjectId() ?? "anonymous");
                diagnosticContext.Set("IsBot", httpContext.User.IsBot());
                diagnosticContext.Set("Ip", httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
                var route = (httpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
                if (route is not null)
                    diagnosticContext.Set("Route", route);
            };
        });

    /// <summary>
    /// Dev: Information+, coloured console.
    /// Production: Warning+ only, JSON console (Docker → Loki).
    /// </summary>
    public static LoggerConfiguration Build(IHostEnvironment environment, string serviceName)
    {
        var config = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithProperty("Service", serviceName);

        if (environment.IsDevelopment())
        {
            config
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{Service}] {Message:lj}{NewLine}{Exception}");
        }
        else
        {
            config
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                // Security audit trail (login/logout) must survive the Warning+ production
                // floor — it's the only record of who authenticated, when, and from where.
                .MinimumLevel.Override("Audit", LogEventLevel.Information)
                // renderMessage: true adds a "RenderedMessage" field with placeholders
                // ({Email}, {Ip}, ...) already substituted — without it, JsonFormatter only
                // emits the raw MessageTemplate, so Loki/alert emails showed literal "{Email}"
                // instead of the actual value.
                .WriteTo.Console(new JsonFormatter(renderMessage: true));
        }

        return config;
    }
}

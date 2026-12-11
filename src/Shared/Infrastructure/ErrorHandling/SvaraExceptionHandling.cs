using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Svara.Shared.Infrastructure.ErrorHandling;

/// <summary>
/// Standard JSON error handling for the pure-API services: unhandled exceptions and
/// bodiless error status codes are logged with full detail server-side and turned into a
/// generic RFC 7807 ProblemDetails body — callers never see a stack trace or internal message.
/// </summary>
public static class SvaraExceptionHandling
{
    public static IServiceCollection AddSvaraProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var logger = context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("UnhandledException");

                var exception = context.HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
                if (exception is not null)
                {
                    logger.LogError(exception, "Unhandled exception on {Method} {Path}",
                        context.HttpContext.Request.Method, context.HttpContext.Request.Path);
                }
                else if (context.ProblemDetails.Status is >= 500)
                {
                    logger.LogWarning("Unhandled {Status} on {Method} {Path}",
                        context.ProblemDetails.Status, context.HttpContext.Request.Method, context.HttpContext.Request.Path);
                }

                // Never leak internal exception messages to the client.
                if (context.ProblemDetails.Status is >= 500)
                {
                    context.ProblemDetails.Title  = "Възникна грешка";
                    context.ProblemDetails.Detail = "Опитай отново след малко.";
                }
            };
        });

    public static IApplicationBuilder UseSvaraExceptionHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        return app;
    }
}

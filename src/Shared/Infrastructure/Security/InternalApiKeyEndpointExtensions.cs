using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Svara.Shared.Infrastructure.Security;

public static class InternalApiKeyEndpointExtensions
{
    /// <summary>
    /// Guards service-to-service endpoints (no user JWT) with the shared <c>X-Internal-Key</c>
    /// header, checked against the secret at <paramref name="configKey"/>. With no secret
    /// configured the endpoints are open in Development only, and 503 everywhere else.
    /// </summary>
    public static TBuilder RequireInternalApiKey<TBuilder>(this TBuilder builder, string configKey)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var services   = context.HttpContext.RequestServices;
            var configured = services.GetRequiredService<IConfiguration>()[configKey];

            if (string.IsNullOrEmpty(configured))
                return services.GetRequiredService<IHostEnvironment>().IsDevelopment()
                    ? await next(context)
                    : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            var provided = context.HttpContext.Request.Headers[InternalApiKey.HeaderName].ToString();
            return InternalApiKey.Matches(provided, configured)
                ? await next(context)
                : Results.Unauthorized();
        });
}

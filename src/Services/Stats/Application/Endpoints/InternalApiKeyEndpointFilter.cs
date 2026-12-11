using Microsoft.AspNetCore.Http;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Stats.Application.Endpoints;

/// <summary>
/// Guards the service-to-service <c>/api/internal</c> endpoints with the shared
/// <c>X-Internal-Key</c> header. These endpoints carry no user JWT — callers are other
/// backend services (Identity, Chat).
/// </summary>
/// <remarks>
/// When no key is configured the filter allows the request in Development (local convenience)
/// but rejects it with 503 in any other environment, so a misconfigured production deployment
/// fails closed rather than exposing player data.
/// </remarks>
internal sealed class InternalApiKeyEndpointFilter : IEndpointFilter
{
    private readonly IConfiguration   _config;
    private readonly IHostEnvironment _env;

    public InternalApiKeyEndpointFilter(IConfiguration config, IHostEnvironment env)
    {
        _config = config;
        _env    = env;
    }

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var configured = _config["Stats:InternalApiKey"];

        if (string.IsNullOrEmpty(configured))
        {
            if (_env.IsDevelopment())
                return await next(context);

            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var provided = context.HttpContext.Request.Headers[InternalApiKey.HeaderName].ToString();
        if (!InternalApiKey.Matches(provided, configured))
            return Results.Unauthorized();

        return await next(context);
    }
}

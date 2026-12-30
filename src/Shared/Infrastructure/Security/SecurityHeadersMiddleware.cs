using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Svara.Shared.Infrastructure.Security;

public sealed class SecurityHeadersOptions
{
    /// <summary>Pure-API services that never serve HTML (Game, Stats).</summary>
    public const string StrictApi =
        "default-src 'none'; frame-ancestors 'none'";

    /// <summary>Browser UI services that serve Razor Pages / SPA (Identity). challenges.cloudflare.com is the Turnstile widget.</summary>
    public const string BrowserUi =
        "default-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "script-src 'self' 'unsafe-inline' https://challenges.cloudflare.com; " +
        "frame-src https://challenges.cloudflare.com; " +
        "img-src 'self' data:; " +
        "frame-ancestors 'none'";

    public string ContentSecurityPolicy { get; set; } = StrictApi;
}

public sealed class SecurityHeadersMiddleware(
    RequestDelegate next,
    IHostEnvironment env,
    SecurityHeadersOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;

        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"]         = "DENY";
        headers["Referrer-Policy"]         = "strict-origin-when-cross-origin";
        headers["X-XSS-Protection"]        = "0";
        headers["Content-Security-Policy"] = options.ContentSecurityPolicy;
        headers["Permissions-Policy"]      = "geolocation=(), microphone=(), camera=()";

        // HSTS only over HTTPS — skip in development where self-signed certs are common.
        if (!env.IsDevelopment())
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";

        await next(context);
    }
}

public static class SecurityHeadersExtensions
{
    public static IApplicationBuilder UseSecurityHeaders(
        this IApplicationBuilder app,
        Action<SecurityHeadersOptions>? configure = null)
    {
        var options = new SecurityHeadersOptions();
        configure?.Invoke(options);
        return app.UseMiddleware<SecurityHeadersMiddleware>(options);
    }
}

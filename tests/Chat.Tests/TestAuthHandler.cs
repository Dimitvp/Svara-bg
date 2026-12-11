using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Svara.Chat.Tests;

/// Replaces JWT Bearer in integration tests.
/// For SignalR (WebSocket): reads ?userId=<string>, ?displayName=<string> and ?isGuest=true from the query string.
/// For REST (HTTP): reads X-Test-User-Id, X-Test-User-Name, X-Test-User-Role, and X-Test-User-Guest headers.
/// Each connection passes its own unique userId so tests can represent multiple players.
public sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Header takes priority (REST tests); fall back to query string (SignalR tests).
        var sub  = Request.Headers["X-Test-User-Id"].FirstOrDefault()
                ?? Request.Query["userId"].FirstOrDefault()
                ?? Guid.NewGuid().ToString();

        var name = Request.Headers["X-Test-User-Name"].FirstOrDefault()
                ?? Request.Query["displayName"].FirstOrDefault()
                ?? "Test User";

        var role = Request.Headers["X-Test-User-Role"].FirstOrDefault();

        var isGuest = Request.Headers["X-Test-User-Guest"].FirstOrDefault()
                   ?? Request.Query["isGuest"].FirstOrDefault();

        var claims = new List<Claim>
        {
            new("sub",  sub),
            new("name", name),
        };

        if (role is not null)
            claims.Add(new Claim("role", role));

        if (string.Equals(isGuest, "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("is_guest", "true"));

        // Specify "name" and "role" claim types to match JWT TokenValidationParameters
        // so [Authorize(Roles="Admin")] works correctly with the "role" short claim type.
        var identity  = new ClaimsIdentity(claims, "Test", "name", "role");
        var principal = new ClaimsPrincipal(identity);
        var ticket    = new AuthenticationTicket(principal, "Test");

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

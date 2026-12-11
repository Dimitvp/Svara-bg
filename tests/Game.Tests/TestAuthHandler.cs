using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Svara.Game.Tests;

/// Replaces JWT Bearer in tests. Reads ?playerId=<guid>, ?isGuest=true and ?isBot=true from the
/// query string and creates a ClaimsPrincipal with sub = that guid.
/// Each connection passes its own unique playerId so tests can represent multiple players.
public sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var sub = Request.Query["playerId"].FirstOrDefault()
                  ?? Guid.NewGuid().ToString();

        var claims = new List<Claim> { new("sub", sub) };

        if (string.Equals(Request.Query["isGuest"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("is_guest", "true"));
        if (string.Equals(Request.Query["isBot"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("is_bot", "true"));

        var identity  = new ClaimsIdentity(claims, "Test");
        var principal = new ClaimsPrincipal(identity);
        var ticket    = new AuthenticationTicket(principal, "Test");

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

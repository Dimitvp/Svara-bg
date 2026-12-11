using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Svara.Identity.Data;
using System.Security.Claims;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Controllers;

public sealed class AuthorizeController : Controller
{
    private readonly UserManager<ApplicationUser>   _userManager;
    private readonly SignInManager<ApplicationUser>  _signInManager;
    private readonly ApplicationDbContext         _db;

    public AuthorizeController(
        UserManager<ApplicationUser>  userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext db)
    {
        _userManager   = userManager;
        _signInManager = signInManager;
        _db            = db;
    }

    [HttpGet("~/connect/authorize")]
    [HttpPost("~/connect/authorize")]
    // PKCE (RequireProofKeyForCodeExchange) provides equivalent CSRF protection for the
    // authorization code flow, making the ASP.NET antiforgery cookie redundant here.
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Authorize()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict request not found.");

        var result = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);

        if (!result.Succeeded)
        {
            return Challenge(
                authenticationSchemes: IdentityConstants.ApplicationScheme,
                properties: new AuthenticationProperties
                {
                    RedirectUri = Request.PathBase + Request.Path + QueryString.Create(
                        Request.HasFormContentType
                            ? Request.Form.ToList()
                            : Request.Query.ToList()),
                });
        }

        var user = await _userManager.GetUserAsync(result.Principal!)
            ?? throw new InvalidOperationException("User not found.");

        var principal = await _signInManager.CreateUserPrincipalAsync(user);

        // OpenIddict requires the 'sub' claim to be present and explicitly set.
        // CreateUserPrincipalAsync emits ClaimTypes.NameIdentifier but not Claims.Subject.
        principal.SetClaim(Claims.Subject, user.Id);

        // Include picture claim so SignalR hub can pass avatar to the game table.
        // Use a stable per-user redirect URL (/users/{id}/avatar) rather than the
        // actual filename, so the claim never goes stale when the user re-uploads.
        var profile = await _db.UserProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == user.Id);
        if (profile?.AvatarUrl is { Length: > 0 })
            principal.SetClaim(Claims.Picture, $"/users/{user.Id}/avatar");

        principal.SetScopes(request.GetScopes());
        principal.SetResources("game-api", "stats-api", "chat-api");

        // CreateUserPrincipalAsync emits roles under ASP.NET Identity's long WS-Federation
        // claim type (ClaimTypes.Role). OpenIddict Validation builds its ClaimsIdentity using
        // the short OIDC "role" claim type, so [Authorize(Roles = "...")] on resource servers
        // (and on Identity's own AdminController) never matched without also emitting roles
        // under that short claim type.
        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Count > 0)
            principal.SetClaims(Claims.Role, [.. roles]);

        foreach (var claim in principal.Claims)
        {
            claim.SetDestinations(claim.Type switch
            {
                Claims.Subject or ClaimTypes.NameIdentifier =>
                    new[] { Destinations.AccessToken, Destinations.IdentityToken },
                ClaimTypes.Name or Claims.Name or ClaimTypes.Email or Claims.Email =>
                    new[] { Destinations.AccessToken, Destinations.IdentityToken },
                Claims.Picture =>
                    new[] { Destinations.AccessToken, Destinations.IdentityToken },
                _ => new[] { Destinations.AccessToken },
            });
        }

        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpGet("~/connect/logout")]
    [HttpPost("~/connect/logout")]
    // Logout is initiated by the SPA via a redirect — no session cookie is present at that
    // point, so the antiforgery token cannot be included and must be skipped.
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return SignOut(
            authenticationSchemes: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            properties: new AuthenticationProperties { RedirectUri = "/" });
    }
}

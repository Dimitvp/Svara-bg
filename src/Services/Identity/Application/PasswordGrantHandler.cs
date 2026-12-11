using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Svara.Identity.Data;
using Svara.Shared.Infrastructure.Security;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Application;

public sealed class PasswordGrantHandler
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    private const string InvalidCredentials = "Invalid username or password.";

    // A player token reaches every API; a bot plays only — Chat and Stats reject its audience,
    // so a bot can never write in chat, whatever its client does.
    private static readonly string[] PlayerResources = ["game-api", "stats-api", "chat-api"];
    private static readonly string[] BotResources    = ["game-api"];

    private readonly UserManager<ApplicationUser> _userManager;

    public PasswordGrantHandler(UserManager<ApplicationUser> userManager)
        => _userManager = userManager;

    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        if (!context.Request.IsPasswordGrantType())
            return;

        var user = await _userManager.FindByEmailAsync(context.Request.Username!)
                ?? await _userManager.FindByNameAsync(context.Request.Username!);

        // Bot accounts sign in only through the bots client, and the bots client signs in only
        // bots: its secret must never become a way to try real players' passwords. Checked before
        // the password, with the same answer as a wrong one.
        var isBotsClient = context.Request.ClientId == BotAccountsOptions.ClientId;
        if (user is null || user.IsBot != isBotsClient
            || !await _userManager.CheckPasswordAsync(user, context.Request.Password!))
        {
            context.Reject(Errors.InvalidGrant, InvalidCredentials);
            return;
        }

        var identity = new ClaimsIdentity("password", Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, user.Id)
                // UserManager.GetUserAsync(User) looks the caller up by NameIdentifier, not "sub".
                .SetClaim(ClaimTypes.NameIdentifier, user.Id)
                .SetClaim(Claims.Email, user.Email!)
                .SetClaim(Claims.Name, user.UserName!);

        if (user.IsBot)
            identity.SetClaim(ClaimsPrincipalExtensions.BotClaim, "true");

        foreach (var role in await _userManager.GetRolesAsync(user))
            identity.AddClaim(new Claim(Claims.Role, role));

        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(context.Request.GetScopes());
        principal.SetResources(user.IsBot ? BotResources : PlayerResources);

        foreach (var claim in principal.Claims)
            claim.SetDestinations(Destinations.AccessToken, Destinations.IdentityToken);

        context.SignIn(principal);
    }
}

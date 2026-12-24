using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Svara.Identity.Application.Services;
using Svara.Identity.Data;
using Svara.Shared.Infrastructure.Security;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Application;

/// <summary>
/// Issues a restricted trial session for a visitor who wants to play without
/// registering: a real <see cref="ApplicationUser"/> row (IsGuest = true), a
/// starting balance of 1000 chips (same as a real account's, to give guests
/// more runway to get hooked before registering), and a token whose
/// "is_guest" claim lets Game/Chat reject guest-forbidden actions server-side.
/// </summary>
public sealed class GuestGrantHandler : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    public const string GrantType = "urn:svara:params:oauth:grant-type:guest";
    public const decimal GuestStartingChips = 1000m;
    private const int MaxUsernameAttempts = 5;

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<GuestGrantHandler> _logger;

    public GuestGrantHandler(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        IWebHostEnvironment env,
        ILogger<GuestGrantHandler> logger)
    {
        _userManager = userManager;
        _db          = db;
        _env         = env;
        _logger      = logger;
    }

    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        if (context.Request.GrantType != GrantType)
            return;

        var user = await CreateGuestUserAsync();
        if (user is null)
        {
            context.Reject(Errors.ServerError, "Could not create guest session.");
            return;
        }

        var defaultsDirectory = Path.Combine(_env.ContentRootPath, "wwwroot/avatars-defaults");
        var avatarUrl = DefaultAvatarPicker.Pick(user.Id, defaultsDirectory);
        _db.UserProfiles.Add(new UserProfile { UserId = user.Id, AvatarUrl = avatarUrl, Chips = GuestStartingChips });
        await _db.SaveChangesAsync();

        // First step of the player funnel (Grafana dashboard "Играчи: от гост до регистрация").
        _logger.LogInformation("Guest session started {UserId}", user.Id);

        var identity = new ClaimsIdentity("guest", Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, user.Id)
                // UserManager.GetUserAsync(User) — used by UserInfoController and elsewhere —
                // looks up the caller by the long WS-Fed NameIdentifier claim, not "sub". Without
                // this, /connect/userinfo 403s for every guest token (silently: OpenIddict returns
                // its generic "insufficient_access" since the controller's null-user check just
                // Challenge()s with no explicit error).
                .SetClaim(ClaimTypes.NameIdentifier, user.Id)
                .SetClaim(Claims.Name, user.UserName!)
                .SetClaim(ClaimsPrincipalExtensions.GuestClaim, "true");

        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(context.Request.GetScopes());
        principal.SetResources("game-api", "stats-api", "chat-api");
        // A guest has no password: this token is the only way back to their account, so it lives
        // as long as the account does. Every refresh carries the lifetime over and renews it.
        principal.SetRefreshTokenLifetime(GuestAccountCleaner.InactivityWindow);

        foreach (var claim in principal.Claims)
            claim.SetDestinations(Destinations.AccessToken, Destinations.IdentityToken);

        context.SignIn(principal);
    }

    // Guest usernames are ASCII-only by design: it both keeps them inside the default
    // AllowedUserNameCharacters policy (Cyrillic isn't in it, and nothing in this codebase
    // widens it) and makes every guest self-labeling wherever Game/Chat surface the raw
    // "name" claim, with no separate "isGuest" plumbing needed at the table.
    private async Task<ApplicationUser?> CreateGuestUserAsync()
    {
        for (var attempt = 0; attempt < MaxUsernameAttempts; attempt++)
        {
            var user = new ApplicationUser
            {
                UserName     = $"Guest{Random.Shared.Next(1000, 9999)}",
                IsGuest      = true,
                LastLoginAt  = DateTimeOffset.UtcNow,
            };

            var result = await _userManager.CreateAsync(user);
            if (result.Succeeded)
                return user;

            if (!result.Errors.Any(e => e.Code == "DuplicateUserName"))
                return null;
        }

        return null;
    }
}

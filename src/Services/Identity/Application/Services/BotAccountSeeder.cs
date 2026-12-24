using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Svara.Identity.Data;

namespace Svara.Identity.Application.Services;

/// <summary>
/// Makes the configured house bot accounts exist, with the configured password and a profile.
/// Idempotent: runs at every startup, creates what is missing, re-hashes a changed password and
/// applies a changed avatar.
/// A configured name already taken by a real player is skipped and logged, never converted.
/// </summary>
public sealed class BotAccountSeeder(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IOptions<BotAccountsOptions> options,
    IWebHostEnvironment env,
    ILogger<BotAccountSeeder> logger)
{
    private readonly BotAccountsOptions _options = options.Value;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (!_options.IsConfigured)
        {
            logger.LogInformation("Bots are not configured (Bots:ClientSecret, Bots:Password, Bots:Accounts) — no bot accounts seeded.");
            return;
        }

        foreach (var userName in _options.Accounts.Distinct(StringComparer.OrdinalIgnoreCase))
            await EnsureBotAsync(userName, ct);
    }

    private async Task EnsureBotAsync(string userName, CancellationToken ct)
    {
        var user = await userManager.FindByNameAsync(userName);
        if (user is { IsBot: false })
        {
            logger.LogError("Bot account {UserName} not seeded: the name belongs to a real player.", userName);
            return;
        }

        if (user is null)
            user = await CreateBotAsync(userName);
        else
            await EnsurePasswordAsync(user);

        if (user is null) return;

        await EnsureProfileAsync(user, ct);
    }

    private async Task EnsureProfileAsync(ApplicationUser user, CancellationToken ct)
    {
        var avatarUrl = AvatarOf(user);
        var profile   = await db.UserProfiles.FindAsync([user.Id], ct);
        if (profile is null)
        {
            db.UserProfiles.Add(new UserProfile
            {
                UserId    = user.Id,
                Chips     = _options.StartingChips,
                AvatarUrl = avatarUrl,
            });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Bot account {UserName} ready with {Chips} chips.", user.UserName, _options.StartingChips);
        }
        else if (avatarUrl is not null && profile.AvatarUrl != avatarUrl)
        {
            profile.AvatarUrl = avatarUrl;
            await db.SaveChangesAsync(ct);
        }
    }

    private string? AvatarOf(ApplicationUser user)
    {
        var defaultsDirectory = Path.Combine(env.ContentRootPath, "wwwroot/avatars-defaults");
        var configured = _options.Avatars.TryGetValue(user.UserName!, out var fileName)
            ? $"/avatars/defaults/{fileName}"
            : null;
        return DefaultAvatarPicker.Pick(user.Id, defaultsDirectory, configured);
    }

    // The bot password is a generated secret, not something a person types, so it is hashed
    // directly instead of going through the human password-strength validators.
    private async Task<ApplicationUser?> CreateBotAsync(string userName)
    {
        var user = new ApplicationUser
        {
            UserName       = userName,
            Email          = $"{userName.ToLowerInvariant()}@bots.svara.invalid",
            EmailConfirmed = true,
            IsBot          = true,
        };
        user.PasswordHash = passwordHasher.HashPassword(user, _options.Password!);

        var result = await userManager.CreateAsync(user);
        if (result.Succeeded) return user;

        logger.LogError("Bot account {UserName} could not be created: {Errors}",
            userName, string.Join("; ", result.Errors.Select(e => e.Description)));
        return null;
    }

    private async Task EnsurePasswordAsync(ApplicationUser user)
    {
        if (user.PasswordHash is not null
            && passwordHasher.VerifyHashedPassword(user, user.PasswordHash, _options.Password!) != PasswordVerificationResult.Failed)
            return;

        user.PasswordHash = passwordHasher.HashPassword(user, _options.Password!);
        await userManager.UpdateSecurityStampAsync(user);
        logger.LogInformation("Bot account {UserName}: password updated from configuration.", user.UserName);
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Svara.Identity.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Controllers;

public sealed class UserInfoController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext       _db;

    public UserInfoController(UserManager<ApplicationUser> userManager, ApplicationDbContext db)
    {
        _userManager = userManager;
        _db          = db;
    }

    [HttpGet("~/connect/userinfo")]
    [HttpPost("~/connect/userinfo")]
    [Authorize(AuthenticationSchemes = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)]
    public async Task<IActionResult> UserInfo()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return Challenge(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Claims.Subject] = await _userManager.GetUserIdAsync(user),
            ["isGuest"]      = user.IsGuest,
        };

        if (User.HasScope(Scopes.Email))
        {
            claims[Claims.Email]         = await _userManager.GetEmailAsync(user) ?? "";
            claims[Claims.EmailVerified] = user.EmailConfirmed;
        }

        if (User.HasScope(Scopes.Profile))
        {
            claims[Claims.Name] = user.UserName ?? "";

            var profile = await _db.UserProfiles.FindAsync(user.Id);
            if (profile is null)
            {
                profile = new UserProfile { UserId = user.Id };
                _db.UserProfiles.Add(profile);
                await _db.SaveChangesAsync();
            }

            claims["chips"] = profile.Chips;
            if (!string.IsNullOrEmpty(profile.AvatarUrl))
            {
                claims[Claims.Picture] = profile.AvatarUrl;
                if (profile.AvatarOffsetX.HasValue) claims["avatarOffsetX"] = profile.AvatarOffsetX.Value;
                if (profile.AvatarOffsetY.HasValue) claims["avatarOffsetY"] = profile.AvatarOffsetY.Value;
                if (profile.AvatarZoom.HasValue)    claims["avatarZoom"]    = profile.AvatarZoom.Value;
            }
        }

        return Ok(claims);
    }
}

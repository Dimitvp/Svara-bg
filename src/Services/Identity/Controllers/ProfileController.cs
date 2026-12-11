using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Validation.AspNetCore;
using Svara.Identity.Application;
using Svara.Identity.Data;
using Svara.Identity.Models;

namespace Svara.Identity.Controllers;

[ApiController]
[Route("account/profile")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
[EnableRateLimiting("Auth")]
public sealed class ProfileController : ControllerBase
{
    private static readonly TimeSpan UsernameCooldown = TimeSpan.FromDays(90);

    private readonly UserManager<ApplicationUser>   _users;
    private readonly ApplicationDbContext         _db;
    private readonly UploadAvatarCommandHandler   _uploadAvatarHandler;
    private readonly IWebHostEnvironment          _env;
    private readonly ILogger<ProfileController>   _logger;
    private readonly IStreakService               _streak;

    public ProfileController(
        UserManager<ApplicationUser>   users,
        ApplicationDbContext         db,
        UploadAvatarCommandHandler   uploadAvatarHandler,
        IWebHostEnvironment          env,
        ILogger<ProfileController>   logger,
        IStreakService               streak)
    {
        _users               = users;
        _db                  = db;
        _uploadAvatarHandler = uploadAvatarHandler;
        _env                 = env;
        _logger              = logger;
        _streak              = streak;
    }

    private static readonly object GuestStreakForbidden =
        new { error = "Гостите не получават ежедневен бонус — регистрирай се, за да го отключиш." };

    private string DefaultsDirectory =>
        Path.Combine(_env.ContentRootPath, "wwwroot/avatars-defaults");

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var (user, profile) = await ResolveAsync();
        if (user is null || profile is null) return Unauthorized();

        var history = await _db.UsernameHistories
            .Where(h => h.UserId == user.Id)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => new { h.Username, h.ChangedAt })
            .ToListAsync();

        var canChange = profile.LastUsernameChangedAt is null
            || DateTime.UtcNow - profile.LastUsernameChangedAt.Value >= UsernameCooldown;

        var nextChangeAt = profile.LastUsernameChangedAt is not null && !canChange
            ? profile.LastUsernameChangedAt.Value.Add(UsernameCooldown)
            : (DateTime?)null;

        return Ok(new
        {
            userId                = user.Id,
            username              = user.UserName,
            email                 = user.Email,
            chips                 = profile.Chips,
            avatarUrl             = profile.AvatarUrl,
            avatarOffsetX         = profile.AvatarOffsetX,
            avatarOffsetY         = profile.AvatarOffsetY,
            avatarZoom            = profile.AvatarZoom,
            lastUsernameChangedAt = profile.LastUsernameChangedAt,
            canChangeUsername     = canChange,
            nextUsernameChangeAt  = nextChangeAt,
            usernameHistory       = history,
        });
    }

    [HttpPut("avatar-position")]
    public async Task<IActionResult> UpdateAvatarPosition([FromBody] AvatarPositionRequest req)
    {
        var (_, profile) = await ResolveAsync();
        if (profile is null) return Unauthorized();

        try
        {
            profile.SetAvatarPosition(req.OffsetX, req.OffsetY, req.Zoom);
            await _db.SaveChangesAsync();
            return NoContent();
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPut("avatar")]
    public async Task<IActionResult> UpdateAvatar([FromBody] UpdateAvatarRequest req)
    {
        var (user, profile) = await ResolveAsync();
        if (user is null || profile is null) return Unauthorized();

        profile.AvatarUrl     = req.AvatarUrl;
        profile.AvatarOffsetX = null;
        profile.AvatarOffsetY = null;
        profile.AvatarZoom    = null;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("avatar")]
    [EnableRateLimiting("AvatarUpload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(2_200_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2_200_000)]
    public async Task<IActionResult> UploadAvatar(IFormFile? avatar, CancellationToken ct)
    {
        var (user, _) = await ResolveAsync();
        if (user is null) return Unauthorized();

        if (avatar is null || avatar.Length == 0)
            return Problem(
                detail:     "Файлът е задължителен.",
                statusCode: StatusCodes.Status400BadRequest,
                title:      "Невалиден файл");

        try
        {
            var url = await _uploadAvatarHandler.HandleAsync(new UploadAvatarCommand(user.Id, avatar), ct);
            return Ok(new { avatarUrl = url });
        }
        catch (AvatarValidationException ex)
        {
            return Problem(
                detail:     ex.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title:      "Невалиден файл");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Avatar upload failed for user {UserId}", user.Id);
            return Problem(
                detail:     "Грешка при качване на аватара.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    [HttpPut("username")]
    public async Task<IActionResult> UpdateUsername([FromBody] UpdateUsernameRequest req)
    {
        var (user, profile) = await ResolveAsync();
        if (user is null || profile is null) return Unauthorized();

        var canChange = profile.LastUsernameChangedAt is null
            || DateTime.UtcNow - profile.LastUsernameChangedAt.Value >= UsernameCooldown;

        if (!canChange)
        {
            var nextAt = profile.LastUsernameChangedAt!.Value.Add(UsernameCooldown);
            return BadRequest($"Можеш да смениш потребителското си иmе след {nextAt:dd.MM.yyyy}.");
        }

        if (string.Equals(user.UserName, req.Username, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Новото потребителско иmе съвпада с текущото.");

        var oldUsername = user.UserName!;
        var result = await _users.SetUserNameAsync(user, req.Username);

        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e =>
                e.Code is "DuplicateUserName"
                    ? $"Потребителското иmе '{req.Username}' вече е заето."
                    : e.Description);
            return BadRequest(errors);
        }

        _db.UsernameHistories.Add(new UsernameHistory
        {
            UserId    = user.Id,
            Username  = oldUsername,
            ChangedAt = DateTime.UtcNow,
        });

        profile.LastUsernameChangedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var (user, _) = await ResolveAsync();
        if (user is null) return Unauthorized();

        var result = await _users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(e => e.Description));

        return NoContent();
    }

    // Public — the registration flow calls this before the user has any token.
    [AllowAnonymous]
    [HttpGet("default-avatars")]
    public IActionResult GetDefaultAvatars()
    {
        var dir = DefaultsDirectory;
        if (!Directory.Exists(dir))
            return Ok(Array.Empty<string>());

        var urls = Directory
            .EnumerateFiles(dir)
            .Where(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".jpg" or ".jpeg" or ".png" or ".webp";
            })
            .OrderBy(Path.GetFileName)
            .Select(f => $"/avatars/defaults/{Path.GetFileName(f)}")
            .ToArray();

        return Ok(urls);
    }

    [HttpPost("avatar/default")]
    public async Task<IActionResult> SetDefaultAvatar([FromBody] SetDefaultAvatarRequest req)
    {
        var (_, profile) = await ResolveAsync();
        if (profile is null) return Unauthorized();

        if (!req.AvatarUrl.StartsWith("/avatars/defaults/", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Невалиден URL на аватар.");

        var fileName = Path.GetFileName(req.AvatarUrl);
        if (string.IsNullOrEmpty(fileName))
            return BadRequest("Невалиден URL на аватар.");

        var physicalPath = Path.Combine(DefaultsDirectory, fileName);
        if (!System.IO.File.Exists(physicalPath))
            return NotFound("Аватарът не е намерен.");

        profile.AvatarUrl     = req.AvatarUrl;
        profile.AvatarOffsetX = null;
        profile.AvatarOffsetY = null;
        profile.AvatarZoom    = null;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("streak")]
    public async Task<IActionResult> GetStreak(CancellationToken ct)
    {
        var (user, _) = await ResolveAsync();
        if (user is null) return Unauthorized();
        if (user.IsGuest) return BadRequest(GuestStreakForbidden);

        return Ok(await _streak.GetStatusAsync(user.Id, ct));
    }

    [HttpPost("streak/claim")]
    public async Task<IActionResult> ClaimStreak(CancellationToken ct)
    {
        var (user, _) = await ResolveAsync();
        if (user is null) return Unauthorized();
        if (user.IsGuest) return BadRequest(GuestStreakForbidden);

        return Ok(await _streak.ClaimAsync(user.Id, ct));
    }

    [HttpGet("chips/history")]
    public async Task<IActionResult> GetChipHistory()
    {
        var (user, _) = await ResolveAsync();
        if (user is null) return Unauthorized();

        var history = await _db.ChipReplenishments
            .Where(r => r.UserId == user.Id)
            .OrderByDescending(r => r.TriggeredAt)
            .Take(100)
            .Select(r => new
            {
                r.AmountAdded,
                r.BalanceBefore,
                r.BalanceAfter,
                Reason      = r.Reason.ToString(),
                r.TriggeredAt,
                r.Note,
            })
            .ToListAsync();

        return Ok(history);
    }

    private async Task<(ApplicationUser? user, UserProfile? profile)> ResolveAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? User.FindFirstValue("sub");
        if (userId is null) return (null, null);

        var user = await _users.FindByIdAsync(userId);
        if (user is null) return (null, null);

        var profile = await _db.UserProfiles.FindAsync(userId);
        if (profile is null)
        {
            profile = new UserProfile { UserId = user.Id };
            _db.UserProfiles.Add(profile);
            await _db.SaveChangesAsync();
        }

        return (user, profile);
    }
}

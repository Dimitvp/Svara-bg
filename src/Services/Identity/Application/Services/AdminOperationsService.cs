using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Svara.Identity.Application.Dtos;
using Svara.Identity.Data;
using Svara.Identity.Domain;

namespace Svara.Identity.Application.Services;

public sealed class AdminOperationsService : IAdminOperationsService
{
    private readonly ApplicationDbContext             _db;
    private readonly UserManager<ApplicationUser>     _userManager;
    private readonly ISystemMessageSender             _messages;
    private readonly ILogger<AdminOperationsService>  _logger;

    public AdminOperationsService(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        ISystemMessageSender messages,
        ILogger<AdminOperationsService> logger)
    {
        _db          = db;
        _userManager = userManager;
        _messages    = messages;
        _logger      = logger;
    }

    public async Task<PagedResult<AdminUserEntry>> ListUsersAsync(
        int page, int size, string? search, CancellationToken ct)
    {
        size = Math.Clamp(size, 1, 100);
        page = Math.Max(1, page);

        var query = from u in _db.Users
                    join p in _db.UserProfiles on u.Id equals p.UserId into profiles
                    from p in profiles.DefaultIfEmpty()
                    where search == null ||
                          u.UserName!.ToLower().Contains(search.ToLower()) ||
                          u.Email!.ToLower().Contains(search.ToLower())
                    orderby u.UserName
                    select new AdminUserEntry(
                        u.Id,
                        u.UserName!,
                        u.Email!,
                        p != null ? p.Chips : 0m,
                        u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow,
                        u.LockoutEnd);

        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);

        return new PagedResult<AdminUserEntry>(items, total, page, size);
    }

    public async Task<AdminUserDetail?> GetUserAsync(string userId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null) return null;

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);

        var recentReplenishments = await _db.ChipReplenishments
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.TriggeredAt)
            .Take(10)
            .Select(r => new ReplenishmentHistoryEntry(
                r.Id, r.UserId, r.AmountAdded, r.BalanceBefore, r.BalanceAfter,
                r.Reason.ToString(), r.TriggeredAt, r.Note))
            .ToListAsync(ct);

        var roles = await _userManager.GetRolesAsync(user);

        return new AdminUserDetail(
            user.Id,
            user.UserName!,
            user.Email!,
            profile?.Chips ?? 0m,
            user.LockoutEnd != null && user.LockoutEnd > DateTimeOffset.UtcNow,
            user.LockoutEnd,
            [.. roles],
            recentReplenishments);
    }

    public async Task<AdminActionResult> BanUserAsync(
        string userId, int? durationDays, string reason, CancellationToken ct)
    {
        if (durationDays.HasValue && durationDays.Value <= 0)
            return AdminActionResult.InvalidInput;

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null) return AdminActionResult.UserNotFound;

        var lockoutEnd = durationDays.HasValue
            ? DateTimeOffset.UtcNow.AddDays(durationDays.Value)
            : DateTimeOffset.MaxValue;

        await _userManager.SetLockoutEnabledAsync(user, true);
        await _userManager.SetLockoutEndDateAsync(user, lockoutEnd);
        await _userManager.UpdateSecurityStampAsync(user);

        _db.PlayerModerationEvents.Add(PlayerModerationEvent.Create(
            userId, PlayerModerationAction.Banned, reason, lockoutEnd, DateTime.UtcNow));
        await _db.SaveChangesAsync(ct);

        var until = durationDays.HasValue
            ? $"до {lockoutEnd:dd.MM.yyyy HH:mm} UTC"
            : "за постоянно";
        await NotifyPlayerAsync(userId,
            $"Акаунтът ти беше блокиран {until}. Причина: {reason}", ct);

        return AdminActionResult.Success;
    }

    public async Task<AdminActionResult> UnbanUserAsync(string userId, string reason, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null) return AdminActionResult.UserNotFound;

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);

        _db.PlayerModerationEvents.Add(PlayerModerationEvent.Create(
            userId, PlayerModerationAction.Unbanned, reason, lockoutEnd: null, DateTime.UtcNow));
        await _db.SaveChangesAsync(ct);

        await NotifyPlayerAsync(userId,
            $"Блокировката на акаунта ти беше премахната. Причина: {reason}", ct);

        return AdminActionResult.Success;
    }

    public async Task<AdminActionResult> AdjustChipsAsync(
        string userId, decimal delta, string reason, CancellationToken ct)
    {
        if (delta == 0m)
            return AdminActionResult.InvalidInput;

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return AdminActionResult.UserNotFound;

        // Cap deductions so chips cannot go below zero.
        var actualDelta = delta >= 0 ? delta : Math.Max(delta, -profile.Chips);

        var record = ChipReplenishment.Create(
            userId, profile.Chips, actualDelta, ReplenishmentReason.AdminAdjustment, DateTime.UtcNow, reason);

        profile.Chips += actualDelta;
        _db.ChipReplenishments.Add(record);
        await _db.SaveChangesAsync(ct);

        var sign = actualDelta >= 0 ? "+" : "";
        await NotifyPlayerAsync(userId,
            $"Администрацията коригира баланса ти с {sign}{actualDelta} стотинки. Причина: {reason}", ct);

        return AdminActionResult.Success;
    }

    /// <summary>Best-effort — the admin action above already succeeded and is what actually
    /// matters; a Chat outage must never surface as a failure of the ban/chip-adjust call itself.</summary>
    private async Task NotifyPlayerAsync(string userId, string content, CancellationToken ct)
    {
        try
        {
            await _messages.SendAsync(userId, content, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send system chat notification to player {UserId}.", userId);
        }
    }
}

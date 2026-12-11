using System.Linq;
using Microsoft.EntityFrameworkCore;
using Svara.Identity.Application.Dtos;
using Svara.Identity.Data;
using Svara.Identity.Domain;

namespace Svara.Identity.Application;

/// <summary>
/// Daily streak bonus: a ladder of chip grants for playing at least one round a day,
/// resetting to day 1 (not day 0) on a missed day. Kept separate from
/// <see cref="ReplenishmentService"/> because it reacts to a single player's claim
/// request rather than running as a scheduled sweep over every profile.
/// </summary>
public sealed class StreakService : IStreakService
{
    private static readonly TimeZoneInfo SofiaTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(ReplenishmentPolicy.StreakTimeZone);

    private readonly ApplicationDbContext    _db;
    private readonly IPlayerActivityProvider _activity;
    private readonly TimeProvider            _time;

    public StreakService(ApplicationDbContext db, IPlayerActivityProvider activity, TimeProvider time)
    {
        _db       = db;
        _activity = activity;
        _time     = time;
    }

    public async Task<StreakStatus> GetStatusAsync(string userId, CancellationToken ct)
    {
        var profile      = await GetProfileAsync(userId, ct);
        var today        = LocalToday();
        var claimedToday = profile.LastStreakClaimDate == today;
        var canClaim     = !claimedToday && await HasPlayedTodayAsync(profile.UserId, today, ct);
        var previewDate  = claimedToday ? today.AddDays(1) : today;

        return BuildStatus(profile, claimedToday, canClaim, previewDate);
    }

    public async Task<StreakClaimResult> ClaimAsync(string userId, CancellationToken ct)
    {
        var profile = await GetProfileAsync(userId, ct);
        var today   = LocalToday();

        if (profile.LastStreakClaimDate == today)
            return new StreakClaimResult(false, 0m, "AlreadyClaimedToday",
                BuildStatus(profile, claimedToday: true, canClaim: false, today.AddDays(1)));

        if (!await HasPlayedTodayAsync(profile.UserId, today, ct))
            return new StreakClaimResult(false, 0m, "NoRoundsPlayedToday",
                BuildStatus(profile, claimedToday: false, canClaim: false, today));

        var claimDay = ComputeClaimDay(profile, today);
        var amount   = ReplenishmentPolicy.StreakAmountForDay(claimDay);
        var before   = profile.Chips;
        var newBal   = Math.Min(before + amount, ReplenishmentPolicy.StreakBalanceCap);
        var granted  = Math.Max(newBal - before, 0m);

        profile.Chips               = newBal;
        profile.StreakDay           = claimDay;
        profile.LastStreakClaimDate = today;

        _db.ChipReplenishments.Add(ChipReplenishment.Create(
            profile.UserId, before, granted, ReplenishmentReason.DailyStreakBonus, _time.GetUtcNow().UtcDateTime));

        await _db.SaveChangesAsync(ct);

        return new StreakClaimResult(true, granted, null,
            BuildStatus(profile, claimedToday: true, canClaim: false, today.AddDays(1)));
    }

    private async Task<UserProfile> GetProfileAsync(string userId, CancellationToken ct)
        => await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct)
           ?? throw new InvalidOperationException($"No profile for user {userId}.");

    /// <summary>What streak day a claim landing on <paramref name="claimDate"/> would produce,
    /// given the profile's last claim. A gap of more than one day resets to day 1, not day 0 —
    /// a returning player must feel something happen immediately.</summary>
    private static int ComputeClaimDay(UserProfile profile, DateOnly claimDate)
        => profile.LastStreakClaimDate == claimDate.AddDays(-1)
            ? (profile.StreakDay == 7 ? 1 : profile.StreakDay + 1)
            : 1;

    private async Task<bool> HasPlayedTodayAsync(string userId, DateOnly today, CancellationToken ct)
    {
        var localMidnightUtc = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue), SofiaTimeZone);
        var since             = new DateTimeOffset(localMidnightUtc, TimeSpan.Zero);
        var rounds            = await _activity.GetRoundsPlayedAsync(Guid.Parse(userId), since, ct);
        return rounds > 0;
    }

    private DateOnly LocalToday()
    {
        var localNow = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), SofiaTimeZone);
        return DateOnly.FromDateTime(localNow.DateTime);
    }

    private static StreakStatus BuildStatus(UserProfile profile, bool claimedToday, bool canClaim, DateOnly previewDate)
        => new(
            profile.StreakDay,
            claimedToday,
            canClaim,
            ReplenishmentPolicy.StreakAmountForDay(ComputeClaimDay(profile, previewDate)),
            ReplenishmentPolicy.StreakLadder
                .Select((amount, i) => new StreakLadderEntry(i + 1, amount))
                .ToList());
}

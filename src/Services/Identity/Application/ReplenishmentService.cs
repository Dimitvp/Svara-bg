using Microsoft.EntityFrameworkCore;
using Svara.Identity.Data;
using Svara.Identity.Domain;

namespace Svara.Identity.Application;

public sealed class ReplenishmentService : IReplenishmentService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider         _time;

    public ReplenishmentService(ApplicationDbContext db, TimeProvider time)
    {
        _db   = db;
        _time = time;
    }

    public async Task RunDailyReplenishmentAsync(CancellationToken ct)
    {
        var now      = _time.GetUtcNow().UtcDateTime;
        var profiles = await EligibleProfilesQuery().ToListAsync(ct);

        foreach (var profile in profiles)
            await ProcessDailyForProfileAsync(profile, now, ct);

        await _db.SaveChangesAsync(ct);
    }

    public async Task RunDailyReplenishmentForUserAsync(string userId, CancellationToken ct)
    {
        var now     = _time.GetUtcNow().UtcDateTime;
        var profile = await EligibleProfilesQuery().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return;

        await ProcessDailyForProfileAsync(profile, now, ct);
        await _db.SaveChangesAsync(ct);
    }

    // Guests never get a chip top-up — running out is what's supposed to push them
    // toward registering, so the replenishment jobs must never see their profiles.
    // Bots are refilled by Svara.Bots through the internal bot refill endpoint instead.
    private IQueryable<UserProfile> EligibleProfilesQuery()
        => from p in _db.UserProfiles
           join u in _db.Users on p.UserId equals u.Id
           where !u.IsGuest && !u.IsBot
           select p;

    private async Task ProcessDailyForProfileAsync(UserProfile profile, DateTime now, CancellationToken ct)
    {
        if (profile.Chips >= ReplenishmentPolicy.BalanceCap)
            return;

        var cutoff    = now.AddHours(-ReplenishmentPolicy.DailyCooldownHours);
        var hasRecent = await _db.ChipReplenishments
            .AnyAsync(r =>
                r.UserId == profile.UserId &&
                (r.Reason == ReplenishmentReason.DailyRecoveryEmpty ||
                 r.Reason == ReplenishmentReason.DailyRecoveryLow)  &&
                r.TriggeredAt >= cutoff,
                ct);

        if (hasRecent)
            return;

        ReplenishmentReason? reason = profile.Chips switch
        {
            0m                                                        => ReplenishmentReason.DailyRecoveryEmpty,
            > 0m and < ReplenishmentPolicy.DailyRecoveryThreshold     => ReplenishmentReason.DailyRecoveryLow,
            _                                                         => null
        };

        if (reason is null)
            return;

        var amount = ReplenishmentPolicy.DailyRecoveryTarget - profile.Chips;
        var record = ChipReplenishment.Create(profile.UserId, profile.Chips, amount, reason.Value, now);

        profile.Chips += amount;
        _db.ChipReplenishments.Add(record);
    }
}

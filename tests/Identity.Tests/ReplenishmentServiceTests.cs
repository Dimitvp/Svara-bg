using Microsoft.EntityFrameworkCore;
using Svara.Identity.Data;

namespace Svara.Identity.Tests;

public sealed class ReplenishmentServiceTests : IDisposable
{
    private readonly ApplicationDbContext _db;
    private readonly FakeTimeProvider     _time = new();

    public ReplenishmentServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _db = new ApplicationDbContext(options);
        _db.Database.EnsureCreated();
    }

    public void Dispose() => _db.Dispose();

    private ReplenishmentService CreateService() =>
        new(_db, _time);

    private async Task<(ApplicationUser user, UserProfile profile)> CreateUserAsync(decimal chips, bool isGuest = false, bool isBot = false)
    {
        var user = new ApplicationUser
        {
            Id             = Guid.NewGuid().ToString(),
            UserName       = Guid.NewGuid().ToString("N"),
            NormalizedUserName = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            SecurityStamp  = Guid.NewGuid().ToString(),
            IsGuest        = isGuest,
            IsBot          = isBot,
        };
        _db.Users.Add(user);

        var profile = new UserProfile { UserId = user.Id, Chips = chips };
        _db.UserProfiles.Add(profile);

        await _db.SaveChangesAsync();
        return (user, profile);
    }

    // ── Daily tests ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Daily_Balance_Zero_Tops_Up_To_Target_With_Reason_Empty()
    {
        var (_, profile) = await CreateUserAsync(chips: 0m);
        await CreateService().RunDailyReplenishmentAsync(default);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget);

        var record = await _db.ChipReplenishments.SingleAsync();
        record.Reason.Should().Be(ReplenishmentReason.DailyRecoveryEmpty);
        record.AmountAdded.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget);
        record.BalanceBefore.Should().Be(0m);
        record.BalanceAfter.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget);
    }

    [Fact]
    public async Task Daily_Balance_Low_Tops_Up_To_Target_With_Reason_Low()
    {
        var (_, profile) = await CreateUserAsync(chips: 30m);
        await CreateService().RunDailyReplenishmentAsync(default);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget);

        var record = await _db.ChipReplenishments.SingleAsync();
        record.Reason.Should().Be(ReplenishmentReason.DailyRecoveryLow);
        record.AmountAdded.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget - 30m);
    }

    [Fact]
    public async Task Daily_Balance_At_Threshold_Does_Not_Replenish()
    {
        // Exactly at the threshold (50) — no replenishment
        await CreateUserAsync(chips: ReplenishmentPolicy.DailyRecoveryThreshold);
        await CreateService().RunDailyReplenishmentAsync(default);

        var records = await _db.ChipReplenishments.ToListAsync();
        records.Should().BeEmpty();
    }

    [Fact]
    public async Task Daily_Respects_Cooldown_And_Skips_If_Recent_Grant_Exists()
    {
        var (user, profile) = await CreateUserAsync(chips: 0m);

        // Simulate a replenishment 5 hours ago (within the 20-hour cooldown)
        var recentRecord = ChipReplenishment.Create(
            user.Id, 0m, 200m, ReplenishmentReason.DailyRecoveryEmpty,
            _time.GetUtcNow().UtcDateTime.AddHours(-5));
        _db.ChipReplenishments.Add(recentRecord);
        await _db.SaveChangesAsync();

        await CreateService().RunDailyReplenishmentAsync(default);

        // No new replenishment record created
        var records = await _db.ChipReplenishments.ToListAsync();
        records.Should().HaveCount(1);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(0m);
    }

    [Fact]
    public async Task Daily_Grants_After_Cooldown_Has_Passed()
    {
        var (user, profile) = await CreateUserAsync(chips: 0m);

        // Simulate a replenishment 21 hours ago (outside the 20-hour cooldown)
        var oldRecord = ChipReplenishment.Create(
            user.Id, 0m, 200m, ReplenishmentReason.DailyRecoveryEmpty,
            _time.GetUtcNow().UtcDateTime.AddHours(-21));
        _db.ChipReplenishments.Add(oldRecord);
        await _db.SaveChangesAsync();

        await CreateService().RunDailyReplenishmentAsync(default);

        var records = await _db.ChipReplenishments.ToListAsync();
        records.Should().HaveCount(2);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(ReplenishmentPolicy.DailyRecoveryTarget);
    }

    // ── Guest exclusion ─────────────────────────────────────────────────────
    // Running out of chips is what's supposed to push a guest toward registering,
    // so the replenishment job may never top up a guest profile.

    [Fact]
    public async Task Daily_Skips_Guest_Profiles_Even_At_Zero_Balance()
    {
        var (_, profile) = await CreateUserAsync(chips: 0m, isGuest: true);
        await CreateService().RunDailyReplenishmentAsync(default);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(0m);

        var records = await _db.ChipReplenishments.ToListAsync();
        records.Should().BeEmpty();
    }

    [Fact]
    public async Task Daily_Skips_Bot_Profiles_Even_At_Zero_Balance()
    {
        // House bots are refilled by Svara.Bots through the internal bot refill endpoint.
        var (_, profile) = await CreateUserAsync(chips: 0m, isBot: true);
        await CreateService().RunDailyReplenishmentAsync(default);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(0m);
        (await _db.ChipReplenishments.ToListAsync()).Should().BeEmpty();
    }
}

internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new DateTimeOffset(2026, 5, 18, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    public void SetUtcNow(DateTimeOffset now) => _now = now;
}

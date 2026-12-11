using Microsoft.EntityFrameworkCore;

namespace Svara.Identity.Tests;

public sealed class StreakServiceTests : IDisposable
{
    private readonly ApplicationDbContext    _db;
    private readonly IPlayerActivityProvider _activity = Substitute.For<IPlayerActivityProvider>();
    private readonly FakeTimeProvider        _time     = new();

    // A midweek instant safely inside a single Sofia calendar day, in the EET (UTC+2, no DST) window.
    private static readonly DateTimeOffset SofiaNoonWednesday = new(2027, 1, 6, 10, 0, 0, TimeSpan.Zero);

    public StreakServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _db = new ApplicationDbContext(options);
        _db.Database.EnsureCreated();

        _time.SetUtcNow(SofiaNoonWednesday);
        _activity.GetRoundsPlayedAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                 .Returns(1); // "played a round today" by default; individual tests override
    }

    public void Dispose() => _db.Dispose();

    private StreakService CreateService() => new(_db, _activity, _time);

    private async Task<UserProfile> CreateUserAsync(decimal chips = 0m)
    {
        var user = new ApplicationUser
        {
            Id                 = Guid.NewGuid().ToString(),
            UserName           = Guid.NewGuid().ToString("N"),
            NormalizedUserName = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            SecurityStamp      = Guid.NewGuid().ToString(),
        };
        _db.Users.Add(user);

        var profile = new UserProfile { UserId = user.Id, Chips = chips };
        _db.UserProfiles.Add(profile);

        await _db.SaveChangesAsync();
        return profile;
    }

    [Fact]
    public async Task First_Claim_Lands_On_Day_One()
    {
        var profile = await CreateUserAsync();
        var result  = await CreateService().ClaimAsync(profile.UserId, default);

        result.Claimed.Should().BeTrue();
        result.AmountGranted.Should().Be(ReplenishmentPolicy.StreakLadder[0]); // 100

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(1);
        profile.Chips.Should().Be(ReplenishmentPolicy.StreakLadder[0]);
    }

    [Fact]
    public async Task Consecutive_Days_Advance_One_To_Three()
    {
        var profile = await CreateUserAsync();
        var service = CreateService();

        await service.ClaimAsync(profile.UserId, default); // day 1
        _time.Advance(TimeSpan.FromDays(1));
        await service.ClaimAsync(profile.UserId, default); // day 2
        _time.Advance(TimeSpan.FromDays(1));
        var third = await service.ClaimAsync(profile.UserId, default); // day 3

        third.AmountGranted.Should().Be(ReplenishmentPolicy.StreakLadder[2]); // 200

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(3);
        profile.Chips.Should().Be(ReplenishmentPolicy.StreakLadder.Take(3).Sum());
    }

    [Fact]
    public async Task Day_Seven_Wraps_To_Day_One_On_The_Eighth_Day()
    {
        var profile = await CreateUserAsync();
        var service = CreateService();

        for (var i = 0; i < 7; i++)
        {
            await service.ClaimAsync(profile.UserId, default);
            _time.Advance(TimeSpan.FromDays(1));
        }

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(7);

        var eighth = await service.ClaimAsync(profile.UserId, default);
        eighth.AmountGranted.Should().Be(ReplenishmentPolicy.StreakLadder[0]); // back to day 1's 100

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(1);
    }

    [Fact]
    public async Task Missed_Day_Resets_To_Day_One_Not_Zero()
    {
        var profile = await CreateUserAsync();
        var service = CreateService();

        await service.ClaimAsync(profile.UserId, default); // day 1
        _time.Advance(TimeSpan.FromDays(1));
        await service.ClaimAsync(profile.UserId, default); // day 2

        _time.Advance(TimeSpan.FromDays(2)); // skip a whole day
        var afterGap = await service.ClaimAsync(profile.UserId, default);

        afterGap.Claimed.Should().BeTrue();
        afterGap.AmountGranted.Should().Be(ReplenishmentPolicy.StreakLadder[0]); // day 1 again, not 0

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(1);
    }

    [Fact]
    public async Task Second_Claim_Same_Day_Grants_Nothing()
    {
        var profile = await CreateUserAsync();
        var service = CreateService();

        await service.ClaimAsync(profile.UserId, default);
        var second = await service.ClaimAsync(profile.UserId, default);

        second.Claimed.Should().BeFalse();
        second.Reason.Should().Be("AlreadyClaimedToday");
        second.AmountGranted.Should().Be(0m);

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(1); // unchanged by the second call
        (await _db.ChipReplenishments.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task No_Rounds_Played_Today_Grants_Nothing_And_Streak_Does_Not_Move()
    {
        _activity.GetRoundsPlayedAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                 .Returns(0);

        var profile = await CreateUserAsync();
        var result  = await CreateService().ClaimAsync(profile.UserId, default);

        result.Claimed.Should().BeFalse();
        result.Reason.Should().Be("NoRoundsPlayedToday");

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(0);
        profile.LastStreakClaimDate.Should().BeNull();
        (await _db.ChipReplenishments.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Balance_At_Streak_Cap_Grants_Zero_But_Streak_Still_Advances()
    {
        var profile = await CreateUserAsync(chips: ReplenishmentPolicy.StreakBalanceCap);
        var result  = await CreateService().ClaimAsync(profile.UserId, default);

        result.Claimed.Should().BeTrue();
        result.AmountGranted.Should().Be(0m);

        await _db.Entry(profile).ReloadAsync();
        profile.StreakDay.Should().Be(1);
        profile.Chips.Should().Be(ReplenishmentPolicy.StreakBalanceCap);

        var record = await _db.ChipReplenishments.SingleAsync();
        record.Reason.Should().Be(ReplenishmentReason.DailyStreakBonus);
        record.AmountAdded.Should().Be(0m);
    }

    [Fact]
    public async Task Day_Boundary_Uses_Europe_Sofia_Not_Utc()
    {
        // 23:00 UTC on a Sunday in January is already 01:00 Monday in Sofia (UTC+2, no DST).
        // A UTC-boundary bug would record this claim on Sunday instead.
        var sundayLateUtc = new DateTimeOffset(2027, 1, 3, 23, 0, 0, TimeSpan.Zero);
        _time.SetUtcNow(sundayLateUtc);

        var profile = await CreateUserAsync();
        await CreateService().ClaimAsync(profile.UserId, default);

        await _db.Entry(profile).ReloadAsync();
        profile.LastStreakClaimDate.Should().Be(new DateOnly(2027, 1, 4)); // Monday, Sofia-local
    }
}

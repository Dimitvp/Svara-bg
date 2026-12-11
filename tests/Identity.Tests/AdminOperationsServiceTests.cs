using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Svara.Identity.Tests;

public sealed class AdminOperationsServiceTests : IDisposable
{
    private readonly ServiceProvider              _provider;
    private readonly ApplicationDbContext         _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ISystemMessageSender         _messages = Substitute.For<ISystemMessageSender>();

    public AdminOperationsServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o =>
            o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        _provider    = services.BuildServiceProvider();
        _db          = _provider.GetRequiredService<ApplicationDbContext>();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
    }

    public void Dispose() => _provider.Dispose();

    private AdminOperationsService CreateService() =>
        new(_db, _userManager, _messages, NullLogger<AdminOperationsService>.Instance);

    private async Task<(ApplicationUser user, UserProfile profile)> CreateUserAsync(decimal chips = 100m)
    {
        var user = new ApplicationUser { UserName = $"player-{Guid.NewGuid():N}", Email = $"{Guid.NewGuid():N}@svara.bg" };
        var result = await _userManager.CreateAsync(user);
        result.Succeeded.Should().BeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));

        var profile = new UserProfile { UserId = user.Id, Chips = chips };
        _db.UserProfiles.Add(profile);
        await _db.SaveChangesAsync();

        return (user, profile);
    }

    // ── Ban / unban ──────────────────────────────────────────────────────────

    [Fact]
    public async Task BanUser_NoDuration_LocksOutPermanently()
    {
        var (user, _) = await CreateUserAsync();

        var result = await CreateService().BanUserAsync(user.Id, durationDays: null, "Измама", default);

        result.Should().Be(AdminActionResult.Success);
        (await _userManager.IsLockedOutAsync(user)).Should().BeTrue();
        var reloaded = await _userManager.FindByIdAsync(user.Id);
        reloaded!.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
    }

    [Fact]
    public async Task BanUser_WithDuration_SetsTimedLockout()
    {
        var (user, _) = await CreateUserAsync();

        await CreateService().BanUserAsync(user.Id, durationDays: 7, "Обидно поведение", default);

        var reloaded = await _userManager.FindByIdAsync(user.Id);
        reloaded!.LockoutEnd.Should().NotBeNull();
        reloaded.LockoutEnd!.Value.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task BanUser_NonPositiveDuration_ReturnsInvalidInput()
    {
        var (user, _) = await CreateUserAsync();

        var result = await CreateService().BanUserAsync(user.Id, durationDays: 0, "test", default);

        result.Should().Be(AdminActionResult.InvalidInput);
        (await _userManager.IsLockedOutAsync(user)).Should().BeFalse();
    }

    [Fact]
    public async Task BanUser_UnknownUser_ReturnsUserNotFound()
    {
        var result = await CreateService().BanUserAsync("no-such-user", durationDays: null, "test", default);
        result.Should().Be(AdminActionResult.UserNotFound);
    }

    [Fact]
    public async Task BanUser_WritesModerationEventAndNotifiesPlayer()
    {
        var (user, _) = await CreateUserAsync();

        await CreateService().BanUserAsync(user.Id, durationDays: 3, "Измама с чипове", default);

        var moderationEvent = await _db.PlayerModerationEvents.SingleAsync();
        moderationEvent.UserId.Should().Be(user.Id);
        moderationEvent.Action.Should().Be(PlayerModerationAction.Banned);
        moderationEvent.Reason.Should().Be("Измама с чипове");
        moderationEvent.LockoutEnd.Should().NotBeNull();

        await _messages.Received(1).SendAsync(
            user.Id, Arg.Is<string>(s => s.Contains("Измама с чипове")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BanUser_ChatNotificationFails_DoesNotFailTheBan()
    {
        var (user, _) = await CreateUserAsync();
        _messages.SendAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new HttpRequestException("Chat unreachable"));

        var result = await CreateService().BanUserAsync(user.Id, durationDays: null, "test", default);

        result.Should().Be(AdminActionResult.Success);
        (await _userManager.IsLockedOutAsync(user)).Should().BeTrue();
    }

    [Fact]
    public async Task UnbanUser_ClearsLockoutAndFailedAttempts()
    {
        var (user, _) = await CreateUserAsync();
        var service = CreateService();
        await service.BanUserAsync(user.Id, durationDays: null, "test", default);

        var result = await service.UnbanUserAsync(user.Id, "Обжалване прието", default);

        result.Should().Be(AdminActionResult.Success);
        (await _userManager.IsLockedOutAsync(user)).Should().BeFalse();

        var moderationEvent = await _db.PlayerModerationEvents
            .OrderByDescending(m => m.OccurredAt)
            .FirstAsync();
        moderationEvent.Action.Should().Be(PlayerModerationAction.Unbanned);
        moderationEvent.Reason.Should().Be("Обжалване прието");
    }

    // ── Chip adjustment ──────────────────────────────────────────────────────

    [Fact]
    public async Task AdjustChips_PositiveDelta_IncreasesBalanceAndWritesRecord()
    {
        var (_, profile) = await CreateUserAsync(chips: 100m);

        var result = await CreateService().AdjustChipsAsync(profile.UserId, 50m, "Компенсация", default);

        result.Should().Be(AdminActionResult.Success);
        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(150m);

        var record = await _db.ChipReplenishments.SingleAsync();
        record.Reason.Should().Be(ReplenishmentReason.AdminAdjustment);
        record.AmountAdded.Should().Be(50m);
        record.BalanceBefore.Should().Be(100m);
        record.BalanceAfter.Should().Be(150m);
        record.Note.Should().Be("Компенсация");
    }

    [Fact]
    public async Task AdjustChips_NotifiesPlayerWithReason()
    {
        var (_, profile) = await CreateUserAsync(chips: 100m);

        await CreateService().AdjustChipsAsync(profile.UserId, 50m, "Компенсация за бъг", default);

        await _messages.Received(1).SendAsync(
            profile.UserId, Arg.Is<string>(s => s.Contains("Компенсация за бъг") && s.Contains("+50")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AdjustChips_NegativeDeltaLargerThanBalance_ClampsAtZero_NeverNegative()
    {
        var (_, profile) = await CreateUserAsync(chips: 30m);

        await CreateService().AdjustChipsAsync(profile.UserId, -100m, "Корекция на грешка", default);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(0m);

        var record = await _db.ChipReplenishments.SingleAsync();
        record.AmountAdded.Should().Be(-30m); // capped, not -100
    }

    [Fact]
    public async Task AdjustChips_ZeroDelta_ReturnsInvalidInput_WritesNoRecord()
    {
        var (_, profile) = await CreateUserAsync(chips: 30m);

        var result = await CreateService().AdjustChipsAsync(profile.UserId, 0m, "test", default);

        result.Should().Be(AdminActionResult.InvalidInput);
        (await _db.ChipReplenishments.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task AdjustChips_UserWithNoProfile_ReturnsUserNotFound()
    {
        var result = await CreateService().AdjustChipsAsync("no-such-user", 50m, "test", default);
        result.Should().Be(AdminActionResult.UserNotFound);
    }

    // ── Listing / detail ─────────────────────────────────────────────────────

    [Fact]
    public async Task ListUsers_FiltersBySearchTerm_CaseInsensitive()
    {
        await CreateUserAsync(); // noise
        var (target, _) = await CreateUserAsync();
        await _userManager.SetUserNameAsync(target, "SvaraChampion");

        var page = await CreateService().ListUsersAsync(page: 1, size: 20, search: "champion", default);

        page.Items.Should().ContainSingle(u => u.Id == target.Id);
    }

    [Fact]
    public async Task GetUser_UnknownUser_ReturnsNull()
    {
        var detail = await CreateService().GetUserAsync("no-such-user", default);
        detail.Should().BeNull();
    }

    [Fact]
    public async Task GetUser_KnownUser_IncludesChipsAndRecentReplenishments()
    {
        var (user, profile) = await CreateUserAsync(chips: 200m);
        await CreateService().AdjustChipsAsync(profile.UserId, 50m, "test", default);

        var detail = await CreateService().GetUserAsync(user.Id, default);

        detail.Should().NotBeNull();
        detail!.Chips.Should().Be(250m);
        detail.RecentReplenishments.Should().ContainSingle(r => r.Reason == nameof(ReplenishmentReason.AdminAdjustment));
    }
}

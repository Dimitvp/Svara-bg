using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Svara.Identity.Tests;

/// <summary>S1 follow-up: the nightly guest cleanup never deletes a guest sitting at a Game table.</summary>
public sealed class GuestAccountCleanerTests : IDisposable
{
    private readonly ServiceProvider              _provider;
    private readonly ApplicationDbContext         _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ISeatedPlayerLookup          _seated = Substitute.For<ISeatedPlayerLookup>();
    private readonly FakeTimeProvider             _time   = new();

    public GuestAccountCleanerTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        _provider    = services.BuildServiceProvider();
        _db          = _provider.GetRequiredService<ApplicationDbContext>();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        SeatedAre();
    }

    public void Dispose() => _provider.Dispose();

    private GuestAccountCleaner Cleaner() =>
        new(_db, _userManager, _seated, _time, NullLogger<GuestAccountCleaner>.Instance);

    private void SeatedAre(params ApplicationUser[] users) =>
        _seated.GetSeatedPlayerIdsAsync(Arg.Any<CancellationToken>())
            .Returns(new HashSet<string>(users.Select(u => u.Id)));

    private async Task<ApplicationUser> GuestAsync(TimeSpan sessionStartedAgo)
    {
        var guest = new ApplicationUser
        {
            UserName    = $"guest-{Guid.NewGuid():N}",
            IsGuest     = true,
            LastLoginAt = _time.GetUtcNow() - sessionStartedAgo,
        };
        (await _userManager.CreateAsync(guest)).Succeeded.Should().BeTrue();
        return guest;
    }

    private async Task<bool> ExistsAsync(ApplicationUser user) => await _userManager.FindByIdAsync(user.Id) is not null;

    [Fact]
    public async Task Removes_A_Stale_Guest_Who_Is_Not_Seated()
    {
        var stale = await GuestAsync(TimeSpan.FromDays(31));

        (await Cleaner().RemoveStaleGuestsAsync(default)).Should().Be(1);

        (await ExistsAsync(stale)).Should().BeFalse();
    }

    [Fact]
    public async Task Keeps_A_Stale_Guest_Who_Is_Seated_At_A_Table()
    {
        var seatedGuest = await GuestAsync(TimeSpan.FromDays(31));
        var otherStale  = await GuestAsync(TimeSpan.FromDays(31));
        SeatedAre(seatedGuest);

        (await Cleaner().RemoveStaleGuestsAsync(default)).Should().Be(1);

        (await ExistsAsync(seatedGuest)).Should().BeTrue("their table chips are still to be paid back to this account");
        (await ExistsAsync(otherStale)).Should().BeFalse();
    }

    [Fact]
    public async Task Keeps_A_Guest_Who_Visited_In_The_Last_30_Days()
    {
        var fresh = await GuestAsync(TimeSpan.FromDays(29));

        (await Cleaner().RemoveStaleGuestsAsync(default)).Should().Be(0);

        (await ExistsAsync(fresh)).Should().BeTrue();
    }

    [Fact]
    public async Task Removes_Nobody_When_The_Seated_Players_Cannot_Be_Known()
    {
        var stale = await GuestAsync(TimeSpan.FromDays(31));
        _seated.GetSeatedPlayerIdsAsync(Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlySet<string>>>(_ => throw new InvalidOperationException("Redis down"));

        var act = () => Cleaner().RemoveStaleGuestsAsync(default);

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await ExistsAsync(stale)).Should().BeTrue();
    }
}

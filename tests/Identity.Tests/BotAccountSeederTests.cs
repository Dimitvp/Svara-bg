using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Svara.Identity.Tests;

/// <summary>B2: house bot accounts are seeded from configuration, idempotently and safely.</summary>
public sealed class BotAccountSeederTests : IDisposable
{
    private const string Password = "generated-bot-secret";

    private readonly ServiceProvider                  _provider;
    private readonly ApplicationDbContext             _db;
    private readonly UserManager<ApplicationUser>     _userManager;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IWebHostEnvironment              _env = Substitute.For<IWebHostEnvironment>();

    public BotAccountSeederTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        _provider    = services.BuildServiceProvider();
        _db          = _provider.GetRequiredService<ApplicationDbContext>();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _hasher      = _provider.GetRequiredService<IPasswordHasher<ApplicationUser>>();
        _env.ContentRootPath.Returns(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
    }

    public void Dispose() => _provider.Dispose();

    private static BotAccountsOptions Configured(params string[] names) => new()
    {
        ClientSecret  = "client-secret",
        Password      = Password,
        StartingChips = 100_000m,
        Accounts      = [.. names],
    };

    private Task SeedAsync(BotAccountsOptions options) =>
        new BotAccountSeeder(_userManager, _db, _hasher, Options.Create(options), _env,
            NullLogger<BotAccountSeeder>.Instance).SeedAsync();

    private bool PasswordMatches(ApplicationUser user, string password) =>
        _hasher.VerifyHashedPassword(user, user.PasswordHash!, password) != PasswordVerificationResult.Failed;

    [Fact]
    public async Task Creates_Every_Configured_Bot_With_Its_Starting_Chips()
    {
        await SeedAsync(Configured("Pesho", "Gosho"));

        var bots = await _db.Users.Where(u => u.IsBot).ToListAsync();
        bots.Select(b => b.UserName).Should().BeEquivalentTo(["Pesho", "Gosho"]);
        bots.Should().AllSatisfy(b =>
        {
            b.EmailConfirmed.Should().BeTrue();
            b.IsGuest.Should().BeFalse();
            PasswordMatches(b, Password).Should().BeTrue();
        });
        (await _db.UserProfiles.ToListAsync()).Should().HaveCount(2)
            .And.AllSatisfy(p => p.Chips.Should().Be(100_000m));
    }

    [Fact]
    public async Task A_Bot_Wears_Its_Configured_Avatar_Even_When_The_Account_Existed_Before()
    {
        var defaults = Path.Combine(_env.ContentRootPath, "wwwroot/avatars-defaults");
        Directory.CreateDirectory(defaults);
        try
        {
            foreach (var file in new[] { "avatar-m-4.jpg", "avatar-m-9.jpg" })
                await File.WriteAllBytesAsync(Path.Combine(defaults, file), []);
            var options = Configured("Pesho");
            foreach (var file in new[] { "avatar-m-4.jpg", "avatar-m-9.jpg" })
            {
                options.Avatars = new() { ["Pesho"] = file };
                await SeedAsync(options);
                (await _db.UserProfiles.SingleAsync()).AvatarUrl.Should().Be($"/avatars/defaults/{file}");
            }
        }
        finally { Directory.Delete(_env.ContentRootPath, recursive: true); }
    }

    [Fact]
    public async Task Running_Again_Changes_Nothing_And_Keeps_The_Balance()
    {
        await SeedAsync(Configured("Pesho"));
        var profile = await _db.UserProfiles.SingleAsync();
        profile.Chips = 42m;
        await _db.SaveChangesAsync();

        await SeedAsync(Configured("Pesho"));

        (await _db.Users.CountAsync()).Should().Be(1);
        (await _db.UserProfiles.SingleAsync()).Chips.Should().Be(42m);
    }

    [Fact]
    public async Task A_Name_Taken_By_A_Real_Player_Is_Skipped_Not_Converted()
    {
        var player = new ApplicationUser { UserName = "Pesho", Email = "pesho@example.com" };
        (await _userManager.CreateAsync(player)).Succeeded.Should().BeTrue();

        await SeedAsync(Configured("Pesho", "Gosho"));

        (await _userManager.FindByNameAsync("Pesho"))!.IsBot.Should().BeFalse();
        (await _userManager.FindByNameAsync("Gosho"))!.IsBot.Should().BeTrue();
        (await _db.UserProfiles.CountAsync()).Should().Be(1, "only the bot gets a seeded profile");
    }

    [Fact]
    public async Task A_Changed_Password_In_Configuration_Is_Applied()
    {
        await SeedAsync(Configured("Pesho"));

        var rotated = Configured("Pesho");
        rotated.Password = "rotated-secret";
        await SeedAsync(rotated);

        var bot = (await _userManager.FindByNameAsync("Pesho"))!;
        PasswordMatches(bot, "rotated-secret").Should().BeTrue();
        PasswordMatches(bot, Password).Should().BeFalse();
    }

    [Fact]
    public async Task Nothing_Is_Seeded_Without_The_Secrets()
    {
        await SeedAsync(new BotAccountsOptions { Accounts = ["Pesho"] });

        (await _db.Users.AnyAsync()).Should().BeFalse();
    }
}

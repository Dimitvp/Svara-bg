using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Svara.Identity.Controllers;

namespace Svara.Identity.Tests;

public sealed class LaunchInvitationTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly FakeEmailSender _emailSender = new();
    private readonly AdminController _controller;

    public LaunchInvitationTests()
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

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PublicUrl"] = "https://svara.bg/" })
            .Build();

        _controller = new AdminController(
            _db,
            _userManager,
            Substitute.For<IAdminOperationsService>(),
            Substitute.For<IReplenishmentService>(),
            _emailSender,
            config);
    }

    public void Dispose() => _provider.Dispose();

    private async Task CreateUserAsync(string email, bool isBot = false, bool isGuest = false, bool banned = false)
    {
        var user = new ApplicationUser
        {
            UserName   = email.Split('@')[0],
            Email      = email,
            IsBot      = isBot,
            IsGuest    = isGuest,
            LockoutEnd = banned ? DateTimeOffset.UtcNow.AddDays(7) : null,
        };
        var result = await _userManager.CreateAsync(user);
        result.Succeeded.Should().BeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    private static List<SendWelcomeEmailResult> Results(IActionResult result)
        => ((IEnumerable<SendWelcomeEmailResult>)result.Should().BeOfType<OkObjectResult>().Subject.Value!).ToList();

    [Fact]
    public async Task SendLaunchInvitations_Sends_Only_To_Real_Unbanned_Players()
    {
        await CreateUserAsync("player@svara.bg");
        await CreateUserAsync("bot@svara.bg", isBot: true);
        await CreateUserAsync("guest@svara.bg", isGuest: true);
        await CreateUserAsync("banned@svara.bg", banned: true);

        var results = Results(await _controller.SendLaunchInvitations(new SendLaunchInvitationsBody(), default));

        results.Should().ContainSingle().Which.Should().Be(new SendWelcomeEmailResult("player@svara.bg", true, null));
        var sent = _emailSender.Sent.Should().ContainSingle().Subject;
        sent.To.Should().Be("player@svara.bg");
        sent.Subject.Should().Contain("21:00");
        sent.Body.Should().Contain("href=\"https://svara.bg\"").And.Contain("Всяка вечер в 21:00");
    }

    [Fact]
    public async Task SendLaunchInvitations_DryRun_Lists_Recipients_Without_Sending()
    {
        await CreateUserAsync("player@svara.bg");

        var results = Results(await _controller.SendLaunchInvitations(new SendLaunchInvitationsBody(DryRun: true), default));

        results.Should().ContainSingle().Which.Email.Should().Be("player@svara.bg");
        _emailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task SendLaunchInvitations_With_Emails_Sends_Only_To_Those_Addresses()
    {
        await CreateUserAsync("player@svara.bg");
        await CreateUserAsync("other@svara.bg");

        var results = Results(await _controller.SendLaunchInvitations(
            new SendLaunchInvitationsBody(Emails: ["PLAYER@svara.bg"], MeetupHour: "20:30"), default));

        results.Should().ContainSingle().Which.Email.Should().Be("player@svara.bg");
        _emailSender.Sent.Should().ContainSingle().Which.Body.Should().Contain("Всяка вечер в 20:30");
    }

    [Fact]
    public async Task SendLaunchInvitations_Rejects_Malformed_Meetup_Hour()
    {
        var result = await _controller.SendLaunchInvitations(
            new SendLaunchInvitationsBody(MeetupHour: "<b>late</b>"), default);

        result.Should().BeOfType<BadRequestObjectResult>();
        _emailSender.Sent.Should().BeEmpty();
    }
}

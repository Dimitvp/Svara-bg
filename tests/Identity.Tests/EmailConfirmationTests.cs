using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Svara.Identity.Application.Registration;
using Svara.Identity.Application.Services;
using Svara.Identity.Controllers;
using Svara.Identity.Models;
using Svara.Identity.Pages.Account;
using Svara.Shared.IntegrationEvents;

namespace Svara.Identity.Tests;

public sealed class EmailConfirmationTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly UserManager<ApplicationUser> _userManager;

    public EmailConfirmationTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o =>
            o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        _provider    = services.BuildServiceProvider();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
    }

    public void Dispose() => _provider.Dispose();

    private async Task<ApplicationUser> CreateUserAsync(string email, string password)
    {
        var user = new ApplicationUser { UserName = email, Email = email };
        var result = await _userManager.CreateAsync(user, password);
        result.Succeeded.Should().BeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));
        return user;
    }

    private static ConfirmEmailModel CreateConfirmEmailModel(UserManager<ApplicationUser> userManager) =>
        new(userManager, new LoggerFactory())
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
        };

    [Fact]
    public async Task ConfirmEmail_Valid_Token_Confirms_Account()
    {
        var user  = await CreateUserAsync("newplayer@svara.bg", "Correct-Horse-1!");
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);

        var model = CreateConfirmEmailModel(_userManager);
        await model.OnGetAsync(user.Email, token);

        model.Succeeded.Should().BeTrue();
        (await _userManager.IsEmailConfirmedAsync(user)).Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmEmail_Invalid_Token_Fails_Without_Confirming()
    {
        var user = await CreateUserAsync("newplayer2@svara.bg", "Correct-Horse-1!");

        var model = CreateConfirmEmailModel(_userManager);
        await model.OnGetAsync(user.Email, "not-a-real-token");

        model.Succeeded.Should().BeFalse();
        model.ErrorMessage.Should().NotBeNullOrEmpty();
        (await _userManager.IsEmailConfirmedAsync(user)).Should().BeFalse();
    }

    [Fact]
    public async Task ConfirmEmail_Already_Confirmed_Short_Circuits()
    {
        var user  = await CreateUserAsync("newplayer3@svara.bg", "Correct-Horse-1!");
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        (await _userManager.ConfirmEmailAsync(user, token)).Succeeded.Should().BeTrue();

        // A stale/reused link should still land on the success page for an
        // already-confirmed account instead of erroring on the spent token.
        var model = CreateConfirmEmailModel(_userManager);
        await model.OnGetAsync(user.Email, "not-a-real-token");

        model.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmEmail_Missing_Params_Fails()
    {
        var model = CreateConfirmEmailModel(_userManager);
        await model.OnGetAsync(null, null);

        model.Succeeded.Should().BeFalse();
        model.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    // A controller whose bot checks pass for the returned form token (opened 20 seconds ago,
    // Turnstile off), so these tests exercise registration itself.
    private (UsersController Controller, string FormToken) CreateUsersController(
        IEmailSender emailSender, IPlayerRegisteredEventPublisher playerRegisteredPublisher)
    {
        var env = Substitute.For<IWebHostEnvironment>();
        env.ContentRootPath.Returns(Path.GetTempPath());

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PublicUrl"] = "https://svara.bg" })
            .Build();

        var time     = new FakeTimeProvider();
        var options  = Options.Create(new RegistrationProtectionOptions());
        var verifier = Substitute.For<IHumanVerifier>();
        verifier.VerifyAsync(Arg.Any<string?>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var guard    = new RegistrationGuard(
            new RegistrationFormTokens(new EphemeralDataProtectionProvider(), time, options),
            new RegistrationThrottle(new MemoryCache(new MemoryCacheOptions()), options),
            verifier,
            options);
        var formToken = guard.OpenForm().FormToken;
        time.Advance(TimeSpan.FromSeconds(20));

        var controller = new UsersController(
            _userManager, _provider.GetRequiredService<ApplicationDbContext>(), env, emailSender, config,
            new LoggerFactory().CreateLogger<UsersController>(), new LoggerFactory(),
            playerRegisteredPublisher, guard)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        return (controller, formToken);
    }

    [Fact]
    public async Task Register_Blocked_As_Bot_Creates_No_Account_And_Sends_No_Email()
    {
        var emailSender = new FakeEmailSender();
        var (controller, formToken) = CreateUsersController(emailSender, Substitute.For<IPlayerRegisteredEventPublisher>());

        var request = new RegisterRequest("victim@example.com", "Correct-Horse-1!", "DzbWawLmNdXheDqaL",
            FormToken: formToken, Website: "http://spam.example");
        var result  = await controller.Register(request, CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        (await _userManager.FindByEmailAsync("victim@example.com")).Should().BeNull();
        emailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_Success_Sends_Welcome_And_Beta_Emails_With_Confirm_Link()
    {
        var emailSender = new FakeEmailSender();
        var playerRegisteredPublisher = Substitute.For<IPlayerRegisteredEventPublisher>();
        var (controller, formToken) = CreateUsersController(emailSender, playerRegisteredPublisher);

        var request = new RegisterRequest("player5@svara.bg", "Correct-Horse-1!", "Player5", FormToken: formToken);
        var result  = await controller.Register(request, CancellationToken.None);

        result.Should().BeOfType<CreatedResult>();
        emailSender.Sent.Should().HaveCount(2);
        emailSender.Sent.Should().OnlyContain(e => e.To == "player5@svara.bg");
        emailSender.Sent[0].Body.Should().Contain("https://svara.bg/account/confirm-email?email=");

        // Regression: registration must publish PlayerRegisteredEvent so Stats can
        // create the player's row immediately. Without it, Chat has no display name
        // to show for that player until their first completed round and falls back to
        // a placeholder instead of their real name.
        var createdUser = await _userManager.FindByEmailAsync("player5@svara.bg");
        await playerRegisteredPublisher.Received(1).PublishAsync(
            Arg.Is<PlayerRegisteredEvent>(e =>
                e.PlayerId == Guid.Parse(createdUser!.Id) && e.DisplayName == "Player5"),
            Arg.Any<CancellationToken>());
    }
}

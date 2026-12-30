using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Svara.Identity.Pages.Account;

namespace Svara.Identity.Tests;

// Regression coverage for the production login gate: an account whose email hasn't
// been confirmed must never be allowed to sign in, regardless of a correct password.
public sealed class LoginConfirmationGateTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    public LoginConfirmationGateTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddDbContext<ApplicationDbContext>(o =>
            o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.SignIn.RequireConfirmedAccount  = true;
                options.Lockout.AllowedForNewUsers       = false;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        _provider      = services.BuildServiceProvider();
        _userManager   = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _signInManager = _provider.GetRequiredService<SignInManager<ApplicationUser>>();
    }

    public void Dispose() => _provider.Dispose();

    private async Task<ApplicationUser> CreateUserAsync(string email, string password, bool confirmEmail)
    {
        var user = new ApplicationUser { UserName = email, Email = email };
        var result = await _userManager.CreateAsync(user, password);
        result.Succeeded.Should().BeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));

        if (confirmEmail)
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            (await _userManager.ConfirmEmailAsync(user, token)).Succeeded.Should().BeTrue();
        }

        return user;
    }

    [Fact]
    public async Task PasswordSignIn_UnconfirmedEmail_IsNotAllowed_EvenWithCorrectPassword()
    {
        const string password = "Correct-Horse-1!";
        var user = await CreateUserAsync("unconfirmed@svara.bg", password, confirmEmail: false);

        var result = await _signInManager.PasswordSignInAsync(
            user.UserName!, password, isPersistent: false, lockoutOnFailure: false);

        result.IsNotAllowed.Should().BeTrue();
        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task PasswordSignIn_ConfirmedEmail_IsAllowedPastTheGate()
    {
        const string password = "Correct-Horse-1!";
        var user = await CreateUserAsync("confirmed@svara.bg", password, confirmEmail: true);

        // CheckPasswordSignInAsync stops short of the cookie-writing step (which needs a
        // live HttpContext this unit test doesn't have) but still runs the same
        // RequireConfirmedAccount pre-check as PasswordSignInAsync, proving a confirmed
        // account clears the gate that blocks unconfirmed ones above.
        var result = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: false);

        result.IsNotAllowed.Should().BeFalse();
        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirmation_Link_Is_Resent_Only_After_The_Human_Check(bool isHuman)
    {
        var user        = await CreateUserAsync("resend@svara.bg", "Correct-Horse-1!", confirmEmail: false);
        var emailSender = new FakeEmailSender();
        var model = new SignInModel(_signInManager, _userManager, emailSender, new FakeHumanVerifier(isHuman),
            new ConfigurationBuilder().Build(), new LoggerFactory())
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
        };
        model.Input.Email = user.Email!;

        await model.OnPostResendAsync(CancellationToken.None);

        emailSender.SentTo.Should().Be(isHuman ? user.Email : null);
        model.ShowResendConfirmation.Should().Be(!isHuman, "a person who failed the check can try again");
    }
}

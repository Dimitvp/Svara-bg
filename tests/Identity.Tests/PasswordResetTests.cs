using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Svara.Identity.Application.Registration;
using Svara.Identity.Pages.Account;

namespace Svara.Identity.Tests;

public sealed class PasswordResetTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly UserManager<ApplicationUser> _userManager;

    public PasswordResetTests()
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

    private static (ForgotPasswordModel model, FakeEmailSender emailSender) CreateForgotPasswordModel(
        UserManager<ApplicationUser> userManager, bool isHuman = true)
    {
        var emailSender = new FakeEmailSender();
        var model = new ForgotPasswordModel(userManager, emailSender, new FakeHumanVerifier(isHuman), new LoggerFactory())
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
            Url         = new FakeUrlHelper(),
        };
        return (model, emailSender);
    }

    private static ResetPasswordModel CreateResetPasswordModel(UserManager<ApplicationUser> userManager) =>
        new(userManager, new LoggerFactory())
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
        };

    [Fact]
    public async Task ForgotPassword_Existing_Email_Sends_Reset_Link()
    {
        var user = await CreateUserAsync("player@svara.bg", "Correct-Horse-1!");
        var (model, emailSender) = CreateForgotPasswordModel(_userManager);
        model.Input.Email = user.Email!;

        await model.OnPostAsync(CancellationToken.None);

        model.Submitted.Should().BeTrue();
        emailSender.SentTo.Should().Be(user.Email);
        emailSender.SentBody.Should().Contain("/account/reset-password");
    }

    [Fact]
    public async Task ForgotPassword_Unknown_Email_Sends_Nothing_But_Still_Reports_Submitted()
    {
        var (model, emailSender) = CreateForgotPasswordModel(_userManager);
        model.Input.Email = "nobody@svara.bg";

        await model.OnPostAsync(CancellationToken.None);

        model.Submitted.Should().BeTrue();
        emailSender.SentTo.Should().BeNull();
    }

    [Fact]
    public async Task ForgotPassword_That_Fails_The_Human_Check_Sends_Nothing()
    {
        var user = await CreateUserAsync("player5@svara.bg", "Correct-Horse-1!");
        var (model, emailSender) = CreateForgotPasswordModel(_userManager, isHuman: false);
        model.Input.Email = user.Email!;

        await model.OnPostAsync(CancellationToken.None);

        model.Submitted.Should().BeFalse();
        model.ErrorMessage.Should().NotBeNullOrEmpty();
        emailSender.SentTo.Should().BeNull();
    }

    [Fact]
    public async Task ResetPassword_Valid_Token_Changes_Password()
    {
        var user  = await CreateUserAsync("player2@svara.bg", "Correct-Horse-1!");
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);

        var model = CreateResetPasswordModel(_userManager);
        model.Input.Email           = user.Email!;
        model.Input.Token           = token;
        model.Input.NewPassword     = "New-Correct-2@";
        model.Input.ConfirmPassword = "New-Correct-2@";

        await model.OnPostAsync();

        model.Succeeded.Should().BeTrue();
        (await _userManager.CheckPasswordAsync(user, "New-Correct-2@")).Should().BeTrue();
        (await _userManager.CheckPasswordAsync(user, "Correct-Horse-1!")).Should().BeFalse();
    }

    [Fact]
    public async Task ResetPassword_Invalid_Token_Fails_Without_Changing_Password()
    {
        var user = await CreateUserAsync("player3@svara.bg", "Correct-Horse-1!");

        var model = CreateResetPasswordModel(_userManager);
        model.Input.Email           = user.Email!;
        model.Input.Token           = "not-a-real-token";
        model.Input.NewPassword     = "New-Correct-2@";
        model.Input.ConfirmPassword = "New-Correct-2@";

        await model.OnPostAsync();

        model.Succeeded.Should().BeFalse();
        model.ErrorMessage.Should().NotBeNullOrEmpty();
        (await _userManager.CheckPasswordAsync(user, "Correct-Horse-1!")).Should().BeTrue();
    }

    [Fact]
    public async Task ResetPassword_Mismatched_Confirmation_Fails()
    {
        var user  = await CreateUserAsync("player4@svara.bg", "Correct-Horse-1!");
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);

        var model = CreateResetPasswordModel(_userManager);
        model.Input.Email           = user.Email!;
        model.Input.Token           = token;
        model.Input.NewPassword     = "New-Correct-2@";
        model.Input.ConfirmPassword = "Different-3#";

        await model.OnPostAsync();

        model.Succeeded.Should().BeFalse();
        model.ErrorMessage.Should().Be("Паролите не съвпадат.");
    }
}

internal sealed class FakeEmailSender : IEmailSender
{
    public List<SentEmail> Sent { get; } = [];

    public string? SentTo      => Sent.LastOrDefault()?.To;
    public string? SentBody    => Sent.LastOrDefault()?.Body;
    public string? SentReplyTo => Sent.LastOrDefault()?.ReplyTo;

    public Task SendAsync(string to, string subject, string htmlBody, string? replyTo = null, CancellationToken ct = default)
    {
        Sent.Add(new SentEmail(to, subject, htmlBody, replyTo));
        return Task.CompletedTask;
    }

    internal sealed record SentEmail(string To, string Subject, string Body, string? ReplyTo);
}

internal sealed class FakeHumanVerifier(bool isHuman) : IHumanVerifier
{
    public Task<bool> VerifyAsync(string? token, string remoteIp, CancellationToken ct) => Task.FromResult(isHuman);
}

// Url.Page(...) is an extension method that ultimately calls IUrlHelper.RouteUrl.
// implementing RouteUrl here is what actually intercepts it.
internal sealed class FakeUrlHelper : IUrlHelper
{
    public ActionContext ActionContext { get; } = new(new DefaultHttpContext(), new(), new());

    public string? Action(UrlActionContext actionContext) => null;
    public string? Content(string? contentPath) => contentPath;
    public bool IsLocalUrl(string? url) => true;
    public string? Link(string? routeName, object? values) => null;

    public string RouteUrl(UrlRouteContext routeContext)
    {
        var query = new RouteValueDictionary(routeContext.Values)
            .Select(kv => $"{kv.Key}={kv.Value}");
        return $"https://svara.bg/account/reset-password?{string.Join("&", query)}";
    }
}

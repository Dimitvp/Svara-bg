using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Svara.Shared.Infrastructure.Security;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Tests;

/// <summary>
/// B2: bot accounts get a token only through the bots client, and the bots client only for bots —
/// its secret must never become a way to try real players' passwords. A bot token is game-only.
/// </summary>
public sealed class PasswordGrantHandlerTests : IDisposable
{
    private const string Password = "Correct-Horse-1!";

    private readonly ServiceProvider              _provider;
    private readonly UserManager<ApplicationUser> _userManager;

    public PasswordGrantHandlerTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        _provider    = services.BuildServiceProvider();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
    }

    public void Dispose() => _provider.Dispose();

    private async Task<ApplicationUser> UserAsync(string name, bool isBot)
    {
        var user = new ApplicationUser { UserName = name, Email = $"{name}@example.com", IsBot = isBot };
        (await _userManager.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
        return user;
    }

    private async Task<OpenIddictServerEvents.HandleTokenRequestContext> RequestTokenAsync(
        string clientId, string userName, string password = Password)
    {
        var context = new OpenIddictServerEvents.HandleTokenRequestContext(new OpenIddictServerTransaction
        {
            Request = new OpenIddictRequest
            {
                GrantType = GrantTypes.Password,
                ClientId  = clientId,
                Username  = userName,
                Password  = password,
                Scope     = "openid game",
            },
        });
        await new PasswordGrantHandler(_userManager).HandleAsync(context);
        return context;
    }

    [Fact]
    public async Task A_Bot_Through_The_Bots_Client_Gets_A_Game_Only_Bot_Token()
    {
        var bot = await UserAsync("Pesho", isBot: true);

        var context = await RequestTokenAsync(BotAccountsOptions.ClientId, "Pesho");

        context.IsRejected.Should().BeFalse();
        var principal = context.Principal!;
        principal.GetClaim(Claims.Subject).Should().Be(bot.Id);
        principal.IsBot().Should().BeTrue();
        principal.GetResources().Should().BeEquivalentTo(["game-api"]);
    }

    [Fact]
    public async Task A_Real_Player_Through_The_Bots_Client_Is_Refused_Even_With_The_Right_Password()
    {
        await UserAsync("ivan", isBot: false);

        var context = await RequestTokenAsync(BotAccountsOptions.ClientId, "ivan");

        context.IsRejected.Should().BeTrue();
        context.Error.Should().Be(Errors.InvalidGrant);
    }

    [Fact]
    public async Task A_Bot_Through_Any_Other_Client_Is_Refused()
    {
        await UserAsync("Pesho", isBot: true);

        var context = await RequestTokenAsync("svara-dev-cli", "Pesho");

        context.IsRejected.Should().BeTrue();
    }

    [Fact]
    public async Task A_Real_Player_Through_Another_Client_Gets_A_Full_Player_Token()
    {
        await UserAsync("ivan", isBot: false);

        var context = await RequestTokenAsync("svara-dev-cli", "ivan");

        context.IsRejected.Should().BeFalse();
        context.Principal!.IsBot().Should().BeFalse();
        context.Principal!.GetResources().Should().BeEquivalentTo(["game-api", "stats-api", "chat-api"]);
    }

    [Fact]
    public async Task A_Wrong_Bot_Password_Is_Refused()
    {
        await UserAsync("Pesho", isBot: true);

        var context = await RequestTokenAsync(BotAccountsOptions.ClientId, "Pesho", "Wrong-Password-1!");

        context.IsRejected.Should().BeTrue();
    }
}

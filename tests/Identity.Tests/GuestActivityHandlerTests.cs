using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Svara.Shared.Infrastructure.Security;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Tests;

/// <summary>A returning guest keeps their account: every token refresh counts as a visit.</summary>
public sealed class GuestActivityHandlerTests : IDisposable
{
    private readonly ServiceProvider              _provider;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly FakeTimeProvider             _time = new();
    private readonly DateTimeOffset               _firstVisit;

    public GuestActivityHandlerTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        _provider    = services.BuildServiceProvider();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _firstVisit  = _time.GetUtcNow();
    }

    public void Dispose() => _provider.Dispose();

    private async Task<ApplicationUser> UserAsync(bool isGuest)
    {
        var user = new ApplicationUser { UserName = "Guest1234", IsGuest = isGuest, LastLoginAt = _firstVisit };
        (await _userManager.CreateAsync(user)).Succeeded.Should().BeTrue();
        return user;
    }

    private async Task RequestTokenAsync(ApplicationUser user, string grantType, bool guestToken = true)
    {
        var identity = new ClaimsIdentity([new Claim(Claims.Subject, user.Id)]);
        if (guestToken)
            identity.AddClaim(new Claim(ClaimsPrincipalExtensions.GuestClaim, "true"));

        var context = new OpenIddictServerEvents.HandleTokenRequestContext(new OpenIddictServerTransaction
        {
            Request = new OpenIddictRequest { GrantType = grantType },
        })
        {
            Principal = new ClaimsPrincipal(identity),
        };
        await new GuestActivityHandler(_userManager, _time).HandleAsync(context);
    }

    [Fact]
    public async Task A_Guest_Token_Refresh_Counts_As_A_Visit()
    {
        var guest = await UserAsync(isGuest: true);
        _time.Advance(TimeSpan.FromDays(10));

        await RequestTokenAsync(guest, GrantTypes.RefreshToken);

        guest.LastLoginAt.Should().Be(_firstVisit.AddDays(10));
    }

    [Theory]
    [InlineData(false, true, GrantTypes.RefreshToken)]
    [InlineData(false, false, GrantTypes.RefreshToken)]
    [InlineData(true, true, GrantTypes.AuthorizationCode)]
    public async Task Other_Requests_Change_Nothing(bool isGuest, bool guestToken, string grantType)
    {
        var user = await UserAsync(isGuest);
        _time.Advance(TimeSpan.FromDays(10));

        await RequestTokenAsync(user, grantType, guestToken);

        user.LastLoginAt.Should().Be(_firstVisit);
    }
}

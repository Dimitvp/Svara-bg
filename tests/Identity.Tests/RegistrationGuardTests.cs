using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Svara.Identity.Application.Registration;

namespace Svara.Identity.Tests;

public sealed class RegistrationGuardTests : IDisposable
{
    private const string Ip = "203.0.113.7";

    private readonly FakeTimeProvider _time   = new();
    private readonly MemoryCache _cache       = new(new MemoryCacheOptions());
    private readonly IHumanVerifier _verifier = Substitute.For<IHumanVerifier>();
    private readonly RegistrationProtectionOptions _options = new()
    {
        TurnstileSiteKey   = "site-key",
        TurnstileSecretKey = "secret-key",
    };
    private readonly RegistrationGuard _guard;

    public RegistrationGuardTests()
    {
        _verifier.VerifyAsync(Arg.Any<string?>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);

        var options = Options.Create(_options);
        var tokens  = new RegistrationFormTokens(new EphemeralDataProtectionProvider(), _time, options);
        _guard = new RegistrationGuard(tokens, new RegistrationThrottle(_cache, options), _verifier, options);
    }

    public void Dispose() => _cache.Dispose();

    private sealed record Proof(string? FormToken, string? TurnstileToken = "turnstile-ok", string? Website = null)
        : IRegistrationProof;

    private string OpenFormAndWait(TimeSpan wait)
    {
        var token = _guard.OpenForm().FormToken;
        _time.Advance(wait);
        return token;
    }

    [Fact]
    public async Task A_Person_Who_Took_Their_Time_Passes()
    {
        var token = OpenFormAndWait(TimeSpan.FromSeconds(20));

        (await _guard.CheckAsync(new Proof(token), Ip, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Filled_Honeypot_Is_Rejected()
    {
        var token = OpenFormAndWait(TimeSpan.FromSeconds(20));

        var rejection = await _guard.CheckAsync(new Proof(token, Website: "http://spam.example"), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("honeypot");
        rejection.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-protected-token")]
    public async Task Missing_Or_Forged_Form_Token_Is_Rejected(string? formToken)
    {
        var rejection = await _guard.CheckAsync(new Proof(formToken), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("form-token-invalid");
    }

    [Fact]
    public async Task Form_Submitted_Within_Three_Seconds_Is_Rejected()
    {
        var token = OpenFormAndWait(TimeSpan.FromSeconds(1));

        var rejection = await _guard.CheckAsync(new Proof(token), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("too-fast");
    }

    [Fact]
    public async Task Form_Left_Open_Past_Its_Lifetime_Is_Rejected()
    {
        var token = OpenFormAndWait(TimeSpan.FromHours(3));

        var rejection = await _guard.CheckAsync(new Proof(token), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("form-expired");
    }

    [Fact]
    public async Task Failed_Turnstile_Check_Is_Rejected()
    {
        _verifier.VerifyAsync("turnstile-bad", Ip, Arg.Any<CancellationToken>()).Returns(false);
        var token = OpenFormAndWait(TimeSpan.FromSeconds(20));

        var rejection = await _guard.CheckAsync(new Proof(token, "turnstile-bad"), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("turnstile");
    }

    [Fact]
    public async Task Fourth_Account_From_One_Ip_Within_An_Hour_Is_Rejected()
    {
        for (var i = 0; i < 3; i++) _guard.RecordRegistration(Ip);
        var token = OpenFormAndWait(TimeSpan.FromSeconds(20));

        var rejection = await _guard.CheckAsync(new Proof(token), Ip, CancellationToken.None);

        rejection!.Reason.Should().Be("ip-throttle");
        rejection.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        (await _guard.CheckAsync(new Proof(token), "198.51.100.1", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Failed_Attempts_Do_Not_Count_Towards_The_Ip_Limit()
    {
        var token = OpenFormAndWait(TimeSpan.FromSeconds(20));
        for (var i = 0; i < 5; i++)
            await _guard.CheckAsync(new Proof(token, Website: "bot"), Ip, CancellationToken.None);

        (await _guard.CheckAsync(new Proof(token), Ip, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void Form_Carries_The_Site_Key_Only_When_Turnstile_Is_Configured()
    {
        _guard.OpenForm().TurnstileSiteKey.Should().Be("site-key");

        _options.TurnstileSecretKey = null;
        _guard.OpenForm().TurnstileSiteKey.Should().BeNull();
    }
}

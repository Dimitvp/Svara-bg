using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Svara.Bots.Auth;

namespace Svara.Bots.Tests;

/// <summary>
/// Every token request counts against Identity's 5-per-minute-per-IP limit, shared by all bots:
/// tokens are reused until close to expiry, requests are spaced out, and a 429 pauses everyone.
/// </summary>
public sealed class BotAuthenticatorTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 9, 26, 12, 0, 0, TimeSpan.Zero));

    private (BotAuthenticator Authenticator, LoginThrottle Throttle) Create(ScriptedHandler handler)
    {
        var options  = TestSupport.Options();
        var throttle = new LoginThrottle(options, _time);
        var client   = new BotTokenClient(new HttpClient(handler), options, _time);
        return (new BotAuthenticator(client, throttle, _time, NullLogger<BotAuthenticator>.Instance), throttle);
    }

    // Lets the task run up to its next timer, advances the fake clock, and repeats until it is done.
    private async Task<T> CompleteAsync<T>(Task<T> task, TimeSpan step, int maxSteps = 20)
    {
        for (var i = 0; i < maxSteps && !task.IsCompleted; i++)
        {
            await Task.Delay(20);
            if (!task.IsCompleted) _time.Advance(step);
        }
        return await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Reuses_A_Token_Until_It_Is_Close_To_Expiry()
    {
        var player  = Guid.NewGuid();
        var handler = new ScriptedHandler(
            () => TestSupport.TokenResponse(player, expiresIn: 900),
            () => TestSupport.TokenResponse(player, expiresIn: 900));
        var (authenticator, _) = Create(handler);

        var first = await authenticator.GetTokenAsync("Pesho", default);
        _time.Advance(TimeSpan.FromMinutes(12));
        var reused = await authenticator.GetTokenAsync("Pesho", default);

        reused.Should().BeSameAs(first);
        handler.Requests.Should().HaveCount(1);

        _time.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1)); // 1 m 59 s left: renew
        var renewed = await authenticator.GetTokenAsync("Pesho", default);

        renewed.Should().NotBeSameAs(first);
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task Two_Bots_Signing_In_Are_Spaced_By_The_Login_Interval()
    {
        var handler = new ScriptedHandler(
            () => TestSupport.TokenResponse(Guid.NewGuid()),
            () => TestSupport.TokenResponse(Guid.NewGuid()));
        var (authenticator, _) = Create(handler);

        await authenticator.GetTokenAsync("Pesho", default);
        var second = authenticator.GetTokenAsync("Gosho", default);

        await Task.Delay(50);
        second.IsCompleted.Should().BeFalse("the second sign-in waits for the login interval");
        handler.Requests.Should().HaveCount(1);

        _time.Advance(TimeSpan.FromSeconds(15));
        await second.WaitAsync(TimeSpan.FromSeconds(5));
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_Rate_Limited_Request_Waits_Out_Identitys_Window_Then_Retries()
    {
        var handler = new ScriptedHandler(
            () => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            () => TestSupport.TokenResponse(Guid.NewGuid()));
        var (authenticator, _) = Create(handler);
        var started = _time.GetUtcNow();

        var token = await CompleteAsync(authenticator.GetTokenAsync("Pesho", default), TimeSpan.FromSeconds(10));

        token.Should().NotBeNull();
        handler.Requests.Should().HaveCount(2);
        (_time.GetUtcNow() - started).Should().BeGreaterThanOrEqualTo(BotAuthenticator.RateLimitPause);
    }

    [Fact]
    public async Task Refused_Credentials_Are_Reported_Not_Retried()
    {
        var handler = new ScriptedHandler(() => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"error":"invalid_grant"}"""),
        });
        var (authenticator, _) = Create(handler);

        var act = () => authenticator.GetTokenAsync("Pesho", default);

        await act.Should().ThrowAsync<BotLoginRejectedException>().WithMessage("*Pesho*invalid_grant*");
        handler.Requests.Should().HaveCount(1);
    }
}

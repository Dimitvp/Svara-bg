using System.Net;
using Microsoft.Extensions.Time.Testing;
using Svara.Bots.Auth;

namespace Svara.Bots.Tests;

public sealed class BotTokenClientTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 9, 26, 12, 0, 0, TimeSpan.Zero));

    private BotTokenClient Client(ScriptedHandler handler) => new(new HttpClient(handler), TestSupport.Options(), _time);

    [Fact]
    public async Task Asks_For_A_Game_Token_Through_The_Bots_Client_And_Reads_The_Player_Id()
    {
        var playerId = Guid.NewGuid();
        var handler  = new ScriptedHandler(() => TestSupport.TokenResponse(playerId, expiresIn: 900));

        var response = await Client(handler).RequestAsync("Pesho", default);

        response.Outcome.Should().Be(TokenOutcome.Issued);
        response.Token!.PlayerId.Should().Be(playerId);
        response.Token.ExpiresAt.Should().Be(_time.GetUtcNow().AddSeconds(900));

        var (request, body) = handler.Requests.Single();
        request.RequestUri.Should().Be(new Uri("http://identity:8080/connect/token"));
        body.Should().Contain("grant_type=password")
            .And.Contain("client_id=svara-bots")
            .And.Contain("username=Pesho")
            .And.Contain("scope=openid+game");
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "RateLimited")]
    [InlineData(HttpStatusCode.BadRequest, "Rejected")]
    [InlineData(HttpStatusCode.Unauthorized, "Rejected")]
    [InlineData(HttpStatusCode.InternalServerError, "Unavailable")]
    public async Task Maps_Failures_To_An_Outcome(HttpStatusCode status, string expected)
    {
        var handler = new ScriptedHandler(() => new HttpResponseMessage(status)
        {
            Content = new StringContent("""{"error":"invalid_grant"}"""),
        });

        var response = await Client(handler).RequestAsync("Pesho", default);

        response.Outcome.ToString().Should().Be(expected);
        response.Token.Should().BeNull();
    }

    [Fact]
    public void Reads_The_Subject_From_A_Jwt()
    {
        var subject = Guid.NewGuid();

        BotTokenClient.SubjectOf(TestSupport.Jwt(subject)).Should().Be(subject);
    }
}

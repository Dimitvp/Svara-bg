using System.Net;
using System.Net.Http.Json;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Stats.Tests.Api;

/// <summary>The <c>/api/internal</c> endpoints and the <c>X-Internal-Key</c> filter that guards them.</summary>
public sealed class InternalEndpointTests
{
    private sealed record Snapshot(string DisplayName, decimal NetChips, int TotalWins, int TotalRounds);

    [Fact]
    public async Task Missing_Key_Header_Is_Unauthorized()
    {
        await using var factory = new StatsApiFactory();

        var response = await factory.CreateClient().GetAsync(SnapshotUrl(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_Key_Is_Unauthorized()
    {
        await using var factory = new StatsApiFactory();

        var response = await Client(factory, "wrong-key").GetAsync(SnapshotUrl(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Correct_Key_Returns_The_Snapshot()
    {
        await using var factory = new StatsApiFactory();
        PlayerStats player = null!;
        await factory.SeedAsync(s => player = s.Player("Stoyan", netChips: 75m, rounds: 6, wins: 2));

        var snapshot = await Client(factory, StatsApiFactory.InternalKey)
            .GetFromJsonAsync<Snapshot>(SnapshotUrl(player.PlayerId));

        snapshot.Should().Be(new Snapshot("Stoyan", 75m, 2, 6));
    }

    [Fact]
    public async Task Unconfigured_Key_Outside_Development_Fails_Closed()
    {
        await using var factory = new StatsApiFactory { EnvironmentName = "Production", InternalApiKey = null };

        var response = await Client(factory, "anything").GetAsync(SnapshotUrl(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Unconfigured_Key_In_Development_Is_Allowed()
    {
        await using var factory = new StatsApiFactory { EnvironmentName = "Development", InternalApiKey = null };

        var response = await factory.CreateClient().GetAsync(SnapshotUrl(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound); // past the filter; no such player
    }

    [Fact]
    public async Task Rounds_Count_Counts_Only_Rounds_Since_The_Given_Instant()
    {
        await using var factory = new StatsApiFactory();
        PlayerStats player = null!;
        await factory.SeedAsync(s =>
        {
            player = s.Player("Nikolay");
            s.Played(player, s.Round(StatsApiFactory.Now.AddDays(-3)), net: 1m);
            s.Played(player, s.Round(StatsApiFactory.Now.AddHours(-5)), net: 1m);
            s.Played(player, s.Round(StatsApiFactory.Now.AddHours(-1)), net: 1m);
        });
        var since = Uri.EscapeDataString(StatsApiFactory.Now.AddDays(-1).ToString("O"));

        var count = await Client(factory, StatsApiFactory.InternalKey)
            .GetFromJsonAsync<int>($"/api/internal/players/{player.PlayerId}/rounds-count?since={since}");

        count.Should().Be(2);
    }

    private static string SnapshotUrl(Guid playerId) => $"/api/internal/players/{playerId}/snapshot";

    private static HttpClient Client(StatsApiFactory factory, string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(InternalApiKey.HeaderName, key);
        return client;
    }
}

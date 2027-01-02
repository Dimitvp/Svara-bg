using System.Net;
using System.Net.Http.Json;
using Svara.Stats.Application.Queries;

namespace Svara.Stats.Tests.Api;

public sealed class LeaderboardEndpointTests
{
    [Fact]
    public async Task Unknown_Period_Is_A_Bad_Request()
    {
        await using var factory = new StatsApiFactory();

        var response = await factory.CreateClient().GetAsync("/leaderboard?period=monthly");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AllTime_Ranks_Players_By_Net_Chips()
    {
        await using var factory = new StatsApiFactory();
        await factory.SeedAsync(s =>
        {
            s.Player("Middle", netChips: 50m);
            s.Player("Top",    netChips: 300m);
            s.Player("Bottom", netChips: -80m);
        });

        var board = await GetLeaderboard(factory, "/leaderboard");

        board.Select(e => (e.Rank, e.DisplayName))
             .Should().Equal((1, "Top"), (2, "Middle"), (3, "Bottom"));
    }

    [Fact]
    public async Task Limit_Caps_The_Number_Of_Entries()
    {
        await using var factory = new StatsApiFactory();
        await factory.SeedAsync(s =>
        {
            s.Player("A", netChips: 3m);
            s.Player("B", netChips: 2m);
            s.Player("C", netChips: 1m);
        });

        var board = await GetLeaderboard(factory, "/leaderboard?limit=2");

        board.Should().HaveCount(2);
    }

    [Fact]
    public async Task Daily_Counts_Only_Rounds_Since_Sofia_Midnight()
    {
        // The factory's clock is 12:00 Sofia time on 6 January; Sofia midnight is 22:00 UTC on 5 January.
        await using var factory = new StatsApiFactory();
        var sofiaMidnight = new DateTimeOffset(2027, 1, 5, 22, 0, 0, TimeSpan.Zero);
        await factory.SeedAsync(s =>
        {
            var player        = s.Player("Ivan");
            var lateNight     = s.Round(sofiaMidnight.AddMinutes(-30)); // 23:30 yesterday in Sofia
            var afterMidnight = s.Round(sofiaMidnight.AddMinutes(30));
            s.Played(player, lateNight,     net: 100m);
            s.Played(player, afterMidnight, net: 15m);
        });

        var board = await GetLeaderboard(factory, "/leaderboard?period=daily");

        board.Should().ContainSingle()
             .Which.Should().BeEquivalentTo(new { DisplayName = "Ivan", NetChips = 15m, TotalRounds = 1, TotalWins = 1 });
    }

    [Fact]
    public async Task Weekly_Counts_Only_The_Last_Seven_Days()
    {
        await using var factory = new StatsApiFactory();
        await factory.SeedAsync(s =>
        {
            var player = s.Player("Maria");
            s.Played(player, s.Round(StatsApiFactory.Now.AddDays(-8)), net: 500m);
            s.Played(player, s.Round(StatsApiFactory.Now.AddDays(-2)), net: 40m);
            s.Played(player, s.Round(StatsApiFactory.Now.AddDays(-1)), net: -10m);
        });

        var board = await GetLeaderboard(factory, "/leaderboard?period=weekly");

        board.Should().ContainSingle()
             .Which.Should().BeEquivalentTo(new { NetChips = 30m, TotalRounds = 2, TotalWins = 1 });
    }

    private static async Task<List<LeaderboardEntry>> GetLeaderboard(StatsApiFactory factory, string url) =>
        (await factory.CreateClient().GetFromJsonAsync<List<LeaderboardEntry>>(url))!;
}

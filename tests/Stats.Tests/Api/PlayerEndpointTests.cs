using System.Net;
using System.Net.Http.Json;
using Svara.Stats.Application.Queries;

namespace Svara.Stats.Tests.Api;

public sealed class PlayerEndpointTests
{
    [Fact]
    public async Task Stats_For_An_Unknown_Player_Is_Not_Found()
    {
        await using var factory = new StatsApiFactory();

        var response = await factory.CreateClient().GetAsync($"/players/{Guid.NewGuid()}/stats");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Stats_Return_The_Players_Totals()
    {
        await using var factory = new StatsApiFactory();
        PlayerStats player = null!;
        await factory.SeedAsync(s => player = s.Player("Georgi", netChips: 120m, rounds: 9, wins: 4));

        var stats = await factory.CreateClient()
            .GetFromJsonAsync<PlayerStatsDto>($"/players/{player.PlayerId}/stats");

        stats.Should().BeEquivalentTo(new
        {
            player.PlayerId, DisplayName = "Georgi", NetChips = 120m, TotalRounds = 9, TotalWins = 4,
        });
    }

    [Fact]
    public async Task History_Pages_Newest_First_With_A_Cursor()
    {
        await using var factory = new StatsApiFactory();
        PlayerStats player = null!;
        var rounds = new List<RoundRecord>();
        await factory.SeedAsync(s =>
        {
            player = s.Player("Petar");
            for (var hoursAgo = 3; hoursAgo >= 1; hoursAgo--)
            {
                var round = s.Round(StatsApiFactory.Now.AddHours(-hoursAgo));
                s.Played(player, round, net: hoursAgo);
                rounds.Add(round);
            }
        });
        var client = factory.CreateClient();
        var url    = $"/players/{player.PlayerId}/history?limit=2";

        var first  = (await client.GetFromJsonAsync<RoundHistoryPage>(url))!;
        var second = (await client.GetFromJsonAsync<RoundHistoryPage>(
            $"{url}&cursor={Uri.EscapeDataString(first.NextCursor!)}"))!;

        first.Items.Select(i => i.RoundId).Should().Equal(rounds[2].RoundId, rounds[1].RoundId);
        second.Items.Select(i => i.RoundId).Should().Equal(rounds[0].RoundId);
        second.NextCursor.Should().BeNull();
    }

    [Fact]
    public async Task History_With_A_Malformed_Cursor_Is_A_Bad_Request()
    {
        await using var factory = new StatsApiFactory();

        var response = await factory.CreateClient()
            .GetAsync($"/players/{Guid.NewGuid()}/history?cursor=not-a-cursor");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Variant_Stats_Group_Rounds_By_Rule_Set()
    {
        await using var factory = new StatsApiFactory();
        PlayerStats player = null!;
        await factory.SeedAsync(s =>
        {
            player = s.Player("Elena");
            s.Played(player, s.Round(StatsApiFactory.Now.AddHours(-3), ThreeSevensVariant.SevensBeat, twoSevens: true), net: 20m);
            s.Played(player, s.Round(StatsApiFactory.Now.AddHours(-2), ThreeSevensVariant.SevensBeat, twoSevens: true, svarka: true), net: -10m, folded: true);
            s.Played(player, s.Round(StatsApiFactory.Now.AddHours(-1), ThreeSevensVariant.SevensBeat, twoSevens: false), net: 5m);
        });

        var variants = await factory.CreateClient()
            .GetFromJsonAsync<List<VariantStatsEntry>>($"/players/{player.PlayerId}/stats/by-variant");

        variants.Should().BeEquivalentTo(new[]
        {
            new { TwoSevensEnabled = false, RoundsPlayed = 1, RoundsWon = 1, RoundsFolded = 0, RoundsSvarka = 0, NetChips = 5m },
            new { TwoSevensEnabled = true,  RoundsPlayed = 2, RoundsWon = 1, RoundsFolded = 1, RoundsSvarka = 1, NetChips = 10m },
        }, o => o.WithStrictOrdering());
    }
}

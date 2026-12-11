using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Benchmarks;

[SimpleJob(RuntimeMoniker.Net90)]
[MemoryDiagnoser]
public class RoundLifecycleBenchmarks
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());
    private readonly TableRules       _rules    = TableRules.Default;

    private List<Seat> _seats = null!;

    [GlobalSetup]
    public void Setup()
    {
        _seats =
        [
            new Seat(PlayerId.New(), 0, 500m),
            new Seat(PlayerId.New(), 1, 500m)
        ];
    }

    [Benchmark]
    public Round FullRound()
    {
        // Re-create seats so each iteration starts clean.
        var seats = new List<Seat>
        {
            new(PlayerId.New(), 0, 500m),
            new(PlayerId.New(), 1, 500m)
        };

        var round = Round.Begin(0, seats, _rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[1], BetAction.Call, 0m);
        round.PlaceBet(seats[0], BetAction.Call, 0m);
        var result = round.Showdown(seats, _rules);
        round.AwardPot(seats.Where(s => s.PlayerId == result.Winners[0]).ToList());
        return round;
    }
}

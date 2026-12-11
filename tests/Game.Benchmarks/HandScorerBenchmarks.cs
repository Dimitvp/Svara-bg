using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;

namespace Svara.Game.Benchmarks;

[SimpleJob(RuntimeMoniker.Net90)]
[MemoryDiagnoser]
public class HandScorerBenchmarks
{
    private readonly HandScorer _scorer = new();
    private readonly TableRules _rules  = TableRules.Default;

    private Hand _flushHand    = null!;
    private Hand _threeOfAKind = null!;
    private Hand _highCard     = null!;

    [GlobalSetup]
    public void Setup()
    {
        _flushHand    = Hand.Of(Card.Of(Suit.Hearts, Rank.Ace),
                                Card.Of(Suit.Hearts, Rank.King),
                                Card.Of(Suit.Hearts, Rank.Queen));
        _threeOfAKind = Hand.Of(Card.Of(Suit.Hearts, Rank.Seven),
                                Card.Of(Suit.Diamonds, Rank.Seven),
                                Card.Of(Suit.Spades, Rank.Seven));
        _highCard     = Hand.Of(Card.Of(Suit.Spades, Rank.Ace),
                                Card.Of(Suit.Hearts, Rank.Nine),
                                Card.Of(Suit.Diamonds, Rank.Seven));
    }

    [Benchmark]
    public HandCombination ScoreFlush() => _scorer.Score(_flushHand, _rules);

    [Benchmark]
    public HandCombination ScoreThreeOfAKind() => _scorer.Score(_threeOfAKind, _rules);

    [Benchmark]
    public HandCombination ScoreHighCard() => _scorer.Score(_highCard, _rules);
}

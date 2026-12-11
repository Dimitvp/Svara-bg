using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Svara.Game.Domain.Entities;

namespace Svara.Game.Benchmarks;

[SimpleJob(RuntimeMoniker.Net90)]
[MemoryDiagnoser]
public class DeckBenchmarks
{
    [Benchmark]
    public Deck Shuffled() => Deck.Shuffled();

    [Benchmark]
    public void Deal32Cards()
    {
        var deck = Deck.Shuffled();
        for (var i = 0; i < 10; i++)
            deck.DealHand();
    }
}

using Svara.Shared.Domain.Services.Evaluators;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services;

/// <summary>
/// Pure orchestrator — builds the evaluation chain once and routes each hand through it.
/// Zero scoring logic lives here; all evaluation is delegated to chain nodes.
/// Register as Singleton: the chain is stateless after construction.
/// </summary>
public sealed class HandScorer : IHandScorer
{
    private readonly IHandEvaluator _chain = BuildChain();

    public HandCombination Score(IReadOnlyList<Card> cards, TableRules rules)
    {
        if (cards.Count != 3)
            throw new ArgumentException("A hand must contain exactly 3 cards.", nameof(cards));

        return _chain.TryEvaluate(cards, rules)!;
    }

    private static IHandEvaluator BuildChain()
    {
        var flush        = new FlushEvaluator();
        var threeAces    = new ThreeAcesEvaluator();
        var threeOfAKind = new ThreeOfAKindEvaluator();
        var twoAces      = new TwoAcesEvaluator();
        var twoSevens    = new TwoSevensEvaluator();
        var threeSevens  = new ThreeSevensEvaluator();
        var highCard     = new HighCardEvaluator();

        // TwoAces/TwoSevens must run before Flush: a hand can qualify for both a special
        // combo (any suit) and a coincidental 2-card same-suit flush at the same time
        // (e.g. 7♦ A♦ A♣ — Two Aces = 22, but 7♦+A♦ also forms an 18-point diamond
        // flush). The chain returns the FIRST match, not the highest score, so whichever
        // evaluator runs first wins outright — it must be the one the rules call for.
        // Two Aces (22) and Two Sevens (23) are always worth more than any flush a
        // leftover card could coincidentally form with one of their two matching cards
        // (max 11+10=21), so putting them first is always correct, not just usually.
        // See svara-rules.md §7: "7♠ 7♦ 10♦ → Two Sevens ... beats same-suit 7♦+10♦=17".
        threeAces.SetNext(threeOfAKind)
                 .SetNext(twoAces)
                 .SetNext(twoSevens)
                 .SetNext(flush)
                 .SetNext(threeSevens)
                 .SetNext(highCard);

        return threeAces;
    }
}

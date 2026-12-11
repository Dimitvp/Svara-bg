using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node. Detects exactly two Aces (any suit) — always 22 pts.
/// Three Aces are handled earlier by ThreeAcesEvaluator.
/// </summary>
public sealed class TwoAcesEvaluator : HandEvaluatorBase
{
    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
    {
        var aces = cards.Where(c => c.Rank == Rank.Ace).ToList();
        if (aces.Count != 2) return PassToNext(cards, rules);

        return HandCombination.TwoAces(aces[0], aces[1]);
    }
}

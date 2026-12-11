using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node. Detects three Aces, including Chechak acting as the third Ace.
/// Must precede ThreeOfAKindEvaluator to return CombinationType.ThreeAces (33 pts).
/// </summary>
public sealed class ThreeAcesEvaluator : HandEvaluatorBase
{
    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
    {
        if (!cards.All(c => c.Rank == Rank.Ace || c.IsChechak))
            return PassToNext(cards, rules);

        return HandCombination.ThreeAces(cards);
    }
}

using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Internal worker — not a chain node.
/// Detects three cards of identical rank.
/// Skips Aces (ThreeAcesEvaluator) and Sevens (ThreeSevensEvaluator).
/// </summary>
public sealed class StandardThreeOfAKindEvaluator
{
    public HandCombination? TryEvaluate(IReadOnlyList<Card> cards)
    {
        if (cards.Select(c => c.Rank).Distinct().Count() != 1) return null;

        var rank = cards[0].Rank;
        if (rank is Rank.Ace or Rank.Seven) return null;

        var score = (decimal)(cards[0].PointValue * 3);
        return HandCombination.ThreeOfAKind(cards, score);
    }
}

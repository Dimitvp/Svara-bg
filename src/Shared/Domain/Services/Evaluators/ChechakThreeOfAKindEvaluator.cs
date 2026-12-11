using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Internal worker — not a chain node.
/// Detects Chechak acting as a third card of matching rank.
/// Skips Aces (ThreeAcesEvaluator) and Sevens (ThreeSevensEvaluator).
/// </summary>
public sealed class ChechakThreeOfAKindEvaluator
{
    public HandCombination? TryEvaluate(IReadOnlyList<Card> cards)
    {
        var chechak = cards.FirstOrDefault(c => c.IsChechak);
        if (chechak is null) return null;

        var others = cards.Where(c => !c.IsChechak).ToList();
        if (others.Count < 2) return null;
        if (others[0].Rank != others[1].Rank) return null;

        var rank = others[0].Rank;
        if (rank is Rank.Ace or Rank.Seven) return null;

        // Chechak contributes its own 11 pts, not the same value as the pair.
        // e.g. K♥ K♦ 7♣ = 10 + 10 + 11 = 31 (not 10 × 3 = 30).
        var score = (decimal)(others[0].PointValue + others[1].PointValue + chechak.PointValue);
        return HandCombination.ThreeOfAKind(cards, score);
    }
}

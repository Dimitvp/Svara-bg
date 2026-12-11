using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Internal worker — not a chain node.
/// Handles flush detection when the 7♣ Chechak is in the hand.
/// Skips same-rank pairs so ThreeXxx evaluators can handle trips correctly.
/// </summary>
public sealed class ChechakFlushEvaluator
{
    public HandCombination? TryEvaluate(IReadOnlyList<Card> cards)
    {
        var chechak = cards.FirstOrDefault(c => c.IsChechak);
        if (chechak is null) return null;

        var others = cards.Where(c => !c.IsChechak).ToList();
        if (others.Count < 2) return null;

        // Same-rank pairs form trips with Chechak — let ThreeXxx evaluators handle them
        if (others[0].Rank == others[1].Rank) return null;

        // 3-card flush: Chechak joins two same-suit cards
        if (others[0].Suit == others[1].Suit)
        {
            var score = (decimal)(chechak.PointValue + others[0].PointValue + others[1].PointValue);
            return HandCombination.Flush(cards, score);
        }

        // 2-card flush: Chechak joins the highest-value other card
        var best = others.MaxBy(c => c.PointValue)!;
        return HandCombination.Flush([chechak, best], (decimal)(chechak.PointValue + best.PointValue));
    }
}

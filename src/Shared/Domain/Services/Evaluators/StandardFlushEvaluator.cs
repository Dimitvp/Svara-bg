using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Internal worker — not a chain node.
/// Handles standard same-suit flush detection with no Chechak special logic.
/// </summary>
public sealed class StandardFlushEvaluator
{
    public HandCombination? TryEvaluate(IReadOnlyList<Card> cards)
    {
        // Exclude Chechak — it is handled exclusively by ChechakFlushEvaluator.
        // Without this guard, a hand like K♣ K♥ 7♣ would be incorrectly treated as
        // a 2-card club flush (K♣ + 7♣ = 21) instead of three-of-a-kind (31).
        var group = cards
            .Where(c => !c.IsChechak)
            .GroupBy(c => c.Suit)
            .FirstOrDefault(g => g.Count() >= 2);

        if (group is null) return null;

        var flushCards = group.ToList();
        var score      = (decimal)flushCards.Sum(c => c.PointValue);
        return HandCombination.Flush(flushCards, score);
    }
}

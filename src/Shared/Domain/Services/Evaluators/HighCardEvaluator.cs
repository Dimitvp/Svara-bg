using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Terminal chain node — always matches, never returns null.
/// Returns the single highest-value card as the combination.
/// </summary>
public sealed class HighCardEvaluator : HandEvaluatorBase
{
    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
    {
        var best = cards.MaxBy(c => c.PointValue)!;
        return HandCombination.HighCard(best);
    }
}

using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node. Detects three Sevens (including Chechak) and scores by table variant.
/// Variant A (SevensBeat): three regular sevens = 34 pts (beats everything).
/// Variant B (AcesBeat):   three regular sevens = 32.5 pts (loses to Three Aces).
/// Variant C (Standard):   three regular sevens = 21 pts (7×3);
///                         two regular sevens + Chechak = 25 pts (7+7+11) — Chechak always contributes 11 pts.
/// Variant C is the classical/standard game; A and B are popular street rule variants.
/// </summary>
public sealed class ThreeSevensEvaluator : HandEvaluatorBase
{
    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
    {
        if (!cards.All(c => c.Rank == Rank.Seven))
            return PassToNext(cards, rules);

        var score = rules.ThreeSevensVariant switch
        {
            ThreeSevensVariant.SevensBeat => 34m,
            ThreeSevensVariant.AcesBeat   => 32.5m,
            // Three plain 7s → 7+7+7=21; two plain 7s + Chechak → 7+7+11=25 (Chechak always contributes 11)
            ThreeSevensVariant.Standard   => (decimal)cards.Sum(c => c.PointValue),
            _ => throw new InvalidOperationException($"Unknown ThreeSevensVariant: {rules.ThreeSevensVariant}")
        };

        return HandCombination.ThreeSevens(cards, score);
    }
}

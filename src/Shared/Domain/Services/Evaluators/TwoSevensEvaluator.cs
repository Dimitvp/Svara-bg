using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node. Detects exactly two regular (non-Chechak) Sevens when table option is ON — 23 pts.
/// Chechak always acts as a joker regardless of this option (svara-rules.md §6) — it never
/// counts toward this pair, even though its rank is also Seven; it falls through to whichever
/// combo it best joins instead (see ChechakFlushEvaluator / ChechakThreeOfAKindEvaluator).
/// Three Sevens are passed to ThreeSevensEvaluator further down the chain.
/// </summary>
public sealed class TwoSevensEvaluator : HandEvaluatorBase
{
    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
    {
        if (!rules.TwoSevensEnabled) return PassToNext(cards, rules);

        // All three cards being Sevens (Chechak included, since its rank is also Seven)
        // belongs to ThreeSevensEvaluator, not here.
        var allSevens = cards.Where(c => c.Rank == Rank.Seven).ToList();
        if (allSevens.Count != 2) return PassToNext(cards, rules);

        // Exactly two Sevens total, but only valid as this combo if BOTH are regular —
        // one regular Seven plus Chechak is not "two regular sevens"; Chechak falls
        // through to act as a joker instead (e.g. joining a flush).
        var regularSevens = allSevens.Where(c => !c.IsChechak).ToList();
        if (regularSevens.Count != 2) return PassToNext(cards, rules);

        return HandCombination.TwoSevens(regularSevens[0], regularSevens[1]);
    }
}

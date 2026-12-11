using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node — pure coordinator. Delegates to sub-evaluators, zero evaluation logic inside.
/// Handles Chechak-extended and standard trips, excluding Aces and Sevens.
/// </summary>
public sealed class ThreeOfAKindEvaluator : HandEvaluatorBase
{
    private readonly ChechakThreeOfAKindEvaluator  _chechak  = new();
    private readonly StandardThreeOfAKindEvaluator _standard = new();

    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
        => _chechak.TryEvaluate(cards)
        ?? _standard.TryEvaluate(cards)
        ?? PassToNext(cards, rules);
}

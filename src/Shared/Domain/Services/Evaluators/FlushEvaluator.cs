using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

/// <summary>
/// Chain node — pure coordinator. Delegates to sub-evaluators, zero evaluation logic inside.
/// Tries Chechak flush first; falls back to standard flush; passes to next if neither matches.
/// </summary>
public sealed class FlushEvaluator : HandEvaluatorBase
{
    private readonly ChechakFlushEvaluator  _chechak  = new();
    private readonly StandardFlushEvaluator _standard = new();

    public override HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules)
        => _chechak.TryEvaluate(cards)
        ?? _standard.TryEvaluate(cards)
        ?? PassToNext(cards, rules);
}

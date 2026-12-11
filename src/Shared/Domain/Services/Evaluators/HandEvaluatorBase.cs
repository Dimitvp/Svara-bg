using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

public abstract class HandEvaluatorBase : IHandEvaluator
{
    private IHandEvaluator? _next;

    public IHandEvaluator SetNext(IHandEvaluator next)
    {
        _next = next;
        return next;
    }

    public abstract HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules);

    protected HandCombination? PassToNext(IReadOnlyList<Card> cards, TableRules rules)
        => _next?.TryEvaluate(cards, rules);
}

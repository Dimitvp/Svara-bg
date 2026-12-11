using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services.Evaluators;

public interface IHandEvaluator
{
    IHandEvaluator SetNext(IHandEvaluator next);
    HandCombination? TryEvaluate(IReadOnlyList<Card> cards, TableRules rules);
}

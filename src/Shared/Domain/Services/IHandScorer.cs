using Svara.Shared.Domain.ValueObjects;

namespace Svara.Shared.Domain.Services;

/// <summary>
/// Evaluates a 3-card hand and returns the best possible combination
/// according to the table's configured rules.
///
/// This is a Domain Service — it encapsulates scoring logic that does not
/// belong to any single Value Object. It has no infrastructure dependencies.
/// </summary>
public interface IHandScorer
{
    /// <summary>
    /// Scores a 3-card hand against the given table rules.
    /// Always returns the highest possible combination for the hand.
    /// </summary>
    /// <param name="cards">Exactly 3 cards dealt to the player.</param>
    /// <param name="rules">The table-level rules that affect scoring.</param>
    /// <returns>The best HandCombination achievable from the given cards.</returns>
    /// <exception cref="ArgumentException">Thrown when cards count is not exactly 3.</exception>
    HandCombination Score(IReadOnlyList<Card> cards, TableRules rules);
}

using Svara.Shared.Domain.Enums;

namespace Svara.Shared.Domain.ValueObjects;

/// <summary>
/// The scored result of evaluating a player's 3-card hand.
/// Immutable — produced by HandScorer, consumed for showdown comparison.
/// Supports decimal score for Variant B where Three Sevens score 32.5 pts.
/// </summary>
public sealed class HandCombination : IComparable<HandCombination>
{
    public CombinationType Type { get; }
    public decimal Score { get; }
    public IReadOnlyList<Card> Cards { get; }

    private HandCombination(CombinationType type, decimal score, IReadOnlyList<Card> cards)
    {
        Type  = type;
        Score = score;
        Cards = cards;
    }

    public static HandCombination HighCard(Card best)
        => new(CombinationType.HighCard, best.PointValue, [best]);

    public static HandCombination Flush(IReadOnlyList<Card> cards, decimal score)
        => new(CombinationType.Flush, score, cards);

    public static HandCombination TwoAces(Card first, Card second)
        => new(CombinationType.TwoAces, 22, [first, second]);

    public static HandCombination TwoSevens(Card first, Card second)
        => new(CombinationType.TwoSevens, 23, [first, second]);

    public static HandCombination ThreeOfAKind(IReadOnlyList<Card> cards, decimal score)
        => new(CombinationType.ThreeOfAKind, score, cards);

    public static HandCombination ThreeSevens(IReadOnlyList<Card> cards, decimal score)
        => new(CombinationType.ThreeSevens, score, cards);

    public static HandCombination ThreeAces(IReadOnlyList<Card> cards)
        => new(CombinationType.ThreeAces, 33, cards);

    public int CompareTo(HandCombination? other)
    {
        if (other is null) return 1;
        return Score.CompareTo(other.Score);
    }

    public static bool operator >(HandCombination left, HandCombination right)
        => left.CompareTo(right) > 0;

    public static bool operator <(HandCombination left, HandCombination right)
        => left.CompareTo(right) < 0;

    public static bool operator >=(HandCombination left, HandCombination right)
        => left.CompareTo(right) >= 0;

    public static bool operator <=(HandCombination left, HandCombination right)
        => left.CompareTo(right) <= 0;

    public override string ToString()
        => $"{Type} — {Score} pts ({string.Join(", ", Cards)})";
}

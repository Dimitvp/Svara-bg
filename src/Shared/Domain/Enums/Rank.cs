namespace Svara.Shared.Domain.Enums;

/// <summary>
/// Represents the rank of a card. Numeric value is ordinal order, not point value.
/// Point values are resolved by Card.PointValue — Jack/Queen/King/Ten all score 10
/// but cannot share the same enum integer.
/// </summary>
public enum Rank
{
    Seven = 1,
    Eight = 2,
    Nine  = 3,
    Ten   = 4,
    Jack  = 5,
    Queen = 6,
    King  = 7,
    Ace   = 8
}

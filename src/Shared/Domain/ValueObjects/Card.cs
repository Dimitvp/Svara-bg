using Svara.Shared.Domain.Enums;

namespace Svara.Shared.Domain.ValueObjects;

/// <summary>
/// Represents a single playing card in the 32-card Svara deck.
/// A card is a Value Object — defined entirely by its Suit and Rank.
/// Two cards with the same Suit and Rank are equal.
/// </summary>
public sealed record Card
{
    public Suit Suit { get; }
    public Rank Rank { get; }

    /// <summary>
    /// Returns true if this is the 7 of Clubs — the special joker card
    /// known as Chechak, Yoncho, Shpoka, or Chotora.
    /// </summary>
    public bool IsChechak => this.Suit == Suit.Clubs && Rank == Rank.Seven;

    /// <summary>
    /// The point value of this card when it participates in a combination.
    /// Jack, Queen, King, and Ten all score 10 pts.
    /// Chechak (7♣) scores 11 pts in any combination it joins.
    /// </summary>
    public int PointValue => IsChechak ? 11 : Rank switch
    {
        Rank.Ace   => 11,
        Rank.King  => 10,
        Rank.Queen => 10,
        Rank.Jack  => 10,
        Rank.Ten   => 10,
        Rank.Nine  => 9,
        Rank.Eight => 8,
        Rank.Seven => 7,
        _ => throw new InvalidOperationException($"Unknown rank: {Rank}")
    };

    private Card(Suit suit, Rank rank)
    {
        Suit = suit;
        Rank = rank;
    }

    public static Card Of(Suit suit, Rank rank) => new(suit, rank);

    public override string ToString() => $"{Rank}{SuitSymbol()}";

    private string SuitSymbol() => Suit switch
    {
        Suit.Clubs    => "♣",
        Suit.Diamonds => "♦",
        Suit.Hearts   => "♥",
        Suit.Spades   => "♠",
        _ => throw new InvalidOperationException($"Unknown suit: {Suit}")
    };
}

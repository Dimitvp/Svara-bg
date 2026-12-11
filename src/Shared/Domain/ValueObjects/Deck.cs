using System.Security.Cryptography;
using Svara.Shared.Domain.Enums;

namespace Svara.Shared.Domain.ValueObjects;

/// <summary>
/// A shuffled 32-card deck used for one round of Svara.
/// Contains exactly one card per Suit/Rank combination (7 through Ace).
/// Stateful — each call to Deal() removes a card from the internal queue.
/// </summary>
public sealed class Deck
{
    private readonly Queue<Card> _cards;

    public int RemainingCards => _cards.Count;

    private Deck(IEnumerable<Card> shuffledCards)
    {
        _cards = new Queue<Card>(shuffledCards);
    }

    /// <summary>Creates a new shuffled 32-card deck using Fisher-Yates + OS CSPRNG.</summary>
    public static Deck Shuffled()
    {
        var cards = AllCards().ToList();
        for (var i = cards.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
        return new Deck(cards);
    }

    /// <summary>Creates a deck in a specific order — for testing only.</summary>
    public static Deck WithCards(IEnumerable<Card> orderedCards) => new(orderedCards);

    /// <summary>Deals the next card from the top of the deck.</summary>
    public Card Deal()
    {
        if (_cards.Count == 0)
            throw new InvalidOperationException("Cannot deal from an empty deck.");

        return _cards.Dequeue();
    }

    /// <summary>Deals a full hand of 3 cards.</summary>
    public IReadOnlyList<Card> DealHand()
    {
        if (_cards.Count < 3)
            throw new InvalidOperationException(
                $"Not enough cards to deal a hand. Remaining: {_cards.Count}");

        return [Deal(), Deal(), Deal()];
    }

    private static IEnumerable<Card> AllCards() =>
        from suit in Enum.GetValues<Suit>()
        from rank in Enum.GetValues<Rank>()
        select Card.Of(suit, rank);
}

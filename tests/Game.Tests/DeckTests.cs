namespace Svara.Game.Tests;

public sealed class DeckTests
{
    [Fact]
    public void Shuffled_Produces_Exactly_32_Cards()
    {
        var deck = Deck.Shuffled();

        deck.RemainingCards.Should().Be(32);
    }

    [Fact]
    public void Shuffled_Contains_No_Duplicate_Cards()
    {
        var deck = Deck.Shuffled();
        var dealt = new List<Card>();
        while (deck.RemainingCards > 0)
            dealt.Add(deck.Deal());

        dealt.Distinct().Should().HaveCount(32);
    }

    [Fact]
    public void Shuffled_Contains_All_Suit_Rank_Combinations()
    {
        var deck = Deck.Shuffled();
        var dealt = new List<Card>();
        while (deck.RemainingCards > 0)
            dealt.Add(deck.Deal());

        var expected =
            from suit in Enum.GetValues<Suit>()
            from rank in Enum.GetValues<Rank>()
            select Card.Of(suit, rank);

        dealt.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void Deal_Removes_One_Card_Per_Call()
    {
        var deck = Deck.Shuffled();

        deck.Deal();

        deck.RemainingCards.Should().Be(31);
    }

    [Fact]
    public void Deal_Throws_When_Deck_Is_Empty()
    {
        var deck = Deck.WithCards([]);

        var act = () => deck.Deal();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DealHand_Returns_Three_Cards()
    {
        var deck = Deck.Shuffled();

        var hand = deck.DealHand();

        hand.Should().HaveCount(3);
        deck.RemainingCards.Should().Be(29);
    }

    [Fact]
    public void DealHand_Throws_When_Fewer_Than_Three_Cards_Remain()
    {
        var deck = Deck.WithCards([
            Card.Of(Suit.Hearts, Rank.Ace),
            Card.Of(Suit.Spades, Rank.King)
        ]);

        var act = () => deck.DealHand();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void WithCards_Preserves_Order()
    {
        var ordered = new[]
        {
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Spades,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.Nine)
        };
        var deck = Deck.WithCards(ordered);

        var dealt = deck.DealHand();

        dealt.Should().Equal(ordered);
    }
}

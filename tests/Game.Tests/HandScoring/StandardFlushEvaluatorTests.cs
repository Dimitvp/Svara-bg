namespace Svara.Game.Tests.HandScoring;

public sealed class StandardFlushEvaluatorTests
{
    private readonly StandardFlushEvaluator _sut = new();

    [Fact]
    public void Returns_ThreeCard_Flush_When_All_Same_Suit()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Hearts, Rank.Queen),
            Card.Of(Suit.Hearts, Rank.Nine));

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(29); // 10 + 10 + 9
        result.Cards.Should().HaveCount(3);
    }

    [Fact]
    public void Returns_TwoCard_Flush_When_Pair_Shares_Suit()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Ace),
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen));

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(21); // 11 + 10
        result.Cards.Should().HaveCount(2);
        result.Cards.Should().AllSatisfy(c => c.Suit.Should().Be(Suit.Hearts));
    }

    [Fact]
    public void Returns_Null_When_All_Different_Suits()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Ace),
            Card.Of(Suit.Spades, Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen));

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_Only_Chechak_Shares_Suit_With_Another_Card()
    {
        // K♣ K♥ 7♣ — Chechak and K♣ are both clubs, but Chechak must not be treated
        // as a regular suit card here. StandardFlushEvaluator must return null so the
        // hand falls through to ThreeOfAKindEvaluator (correct score: 31).
        var cards = Hand(
            Card.Of(Suit.Clubs,  Rank.King),
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Clubs,  Rank.Seven)); // 7♣ = Chechak

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Score_Is_Sum_Of_Flush_Cards()
    {
        var cards = Hand(
            Card.Of(Suit.Clubs, Rank.Nine),
            Card.Of(Suit.Clubs, Rank.Eight),
            Card.Of(Suit.Hearts, Rank.Ace));

        var result = _sut.TryEvaluate(cards);

        result!.Score.Should().Be(17); // 9 + 8
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

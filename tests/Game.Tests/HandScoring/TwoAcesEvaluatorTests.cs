namespace Svara.Game.Tests.HandScoring;

public sealed class TwoAcesEvaluatorTests
{
    private readonly TwoAcesEvaluator _sut = new();
    private static readonly TableRules Rules = TableRules.Default;

    [Fact]
    public void Returns_TwoAces_For_22pts_When_Two_Aces_Present()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades, Rank.King));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.TwoAces);
        result.Score.Should().Be(22);
    }

    [Fact]
    public void Returns_Null_When_Only_One_Ace()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Ace),
            Card.Of(Suit.Spades, Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_No_Aces()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Spades, Rank.Queen),
            Card.Of(Suit.Diamonds, Rank.Jack));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().BeNull();
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

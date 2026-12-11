namespace Svara.Game.Tests.HandScoring;

public sealed class ThreeAcesEvaluatorTests
{
    private readonly ThreeAcesEvaluator _sut = new();
    private static readonly TableRules Rules = TableRules.Default;

    [Fact]
    public void Returns_ThreeAces_For_33pts_When_Three_Aces()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.Ace));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.ThreeAces);
        result.Score.Should().Be(33);
    }

    [Fact]
    public void Returns_Null_When_Only_Two_Aces()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_No_Aces()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().BeNull();
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

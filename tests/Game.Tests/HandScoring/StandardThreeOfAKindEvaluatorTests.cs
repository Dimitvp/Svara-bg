namespace Svara.Game.Tests.HandScoring;

public sealed class StandardThreeOfAKindEvaluatorTests
{
    private readonly StandardThreeOfAKindEvaluator _sut = new();

    [Fact]
    public void Returns_ThreeOfAKind_For_Kings_At_30pts()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(30); // 10 × 3
    }

    [Fact]
    public void Returns_ThreeOfAKind_For_Nines_At_27pts()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Nine),
            Card.Of(Suit.Diamonds, Rank.Nine),
            Card.Of(Suit.Spades,   Rank.Nine));

        var result = _sut.TryEvaluate(cards);

        result!.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(27); // 9 × 3
    }

    [Fact]
    public void Returns_ThreeOfAKind_For_Eights_At_24pts()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Eight),
            Card.Of(Suit.Diamonds, Rank.Eight),
            Card.Of(Suit.Spades,   Rank.Eight));

        var result = _sut.TryEvaluate(cards);

        result!.Score.Should().Be(24); // 8 × 3
    }

    [Fact]
    public void Returns_Null_For_Three_Aces_So_ThreeAcesEvaluator_Can_Handle_Them()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.Ace));

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_For_Three_Sevens_So_ThreeSevensEvaluator_Can_Handle_Them()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.Seven));

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_For_Mixed_Ranks()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen),
            Card.Of(Suit.Spades,   Rank.Jack));

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

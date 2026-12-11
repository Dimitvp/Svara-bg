namespace Svara.Game.Tests.HandScoring;

public sealed class HighCardEvaluatorTests
{
    private readonly HighCardEvaluator _sut = new();
    private static readonly TableRules Rules = TableRules.Default;

    [Fact]
    public void Returns_HighCard_With_Highest_PointValue_Card()
    {
        var cards = Cards(Rank.King, Suit.Spades, Rank.Nine, Suit.Diamonds, Rank.Eight, Suit.Clubs);

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.HighCard);
        result.Score.Should().Be(10);
        result.Cards.Should().ContainSingle(c => c.Rank == Rank.King);
    }

    [Fact]
    public void Ace_Beats_King()
    {
        var cards = Cards(Rank.Ace, Suit.Hearts, Rank.King, Suit.Spades, Rank.Queen, Suit.Diamonds);

        var result = _sut.TryEvaluate(cards, Rules);

        result!.Score.Should().Be(11);
        result.Cards.Should().ContainSingle(c => c.Rank == Rank.Ace);
    }

    [Fact]
    public void Never_Returns_Null()
    {
        var cards = Cards(Rank.Seven, Suit.Spades, Rank.Eight, Suit.Diamonds, Rank.Nine, Suit.Clubs);

        var result = _sut.TryEvaluate(cards, Rules);

        result.Should().NotBeNull();
    }

    private static IReadOnlyList<Card> Cards(
        Rank r1, Suit s1, Rank r2, Suit s2, Rank r3, Suit s3)
        => [Card.Of(s1, r1), Card.Of(s2, r2), Card.Of(s3, r3)];
}

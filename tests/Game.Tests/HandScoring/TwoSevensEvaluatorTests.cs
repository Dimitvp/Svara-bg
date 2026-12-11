namespace Svara.Game.Tests.HandScoring;

public sealed class TwoSevensEvaluatorTests
{
    private readonly TwoSevensEvaluator _sut = new();

    private static readonly TableRules RulesWithTwoSevensOn  =
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true);

    private static readonly TableRules RulesWithTwoSevensOff =
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: false);

    [Fact]
    public void Returns_TwoSevens_For_23pts_When_Option_Is_On()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades, Rank.King));

        var result = _sut.TryEvaluate(cards, RulesWithTwoSevensOn);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.TwoSevens);
        result.Score.Should().Be(23);
    }

    [Fact]
    public void Returns_Null_When_Option_Is_Off()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades, Rank.King));

        var result = _sut.TryEvaluate(cards, RulesWithTwoSevensOff);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_Only_One_Seven()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.Seven),
            Card.Of(Suit.Spades, Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen));

        var result = _sut.TryEvaluate(cards, RulesWithTwoSevensOn);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_One_Seven_Is_Chechak()
    {
        // Regression test: Chechak (7♣) always acts as a joker regardless of the Two
        // Sevens option (svara-rules.md §6) — it must never count as one of the "two
        // regular sevens" here, even though its rank is also Seven.
        var cards = Hand(
            Card.Of(Suit.Clubs,    Rank.Seven), // Chechak
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.TryEvaluate(cards, RulesWithTwoSevensOn);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_For_Three_Sevens_So_ThreeSevensEvaluator_Can_Handle_Them()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.Seven));

        var result = _sut.TryEvaluate(cards, RulesWithTwoSevensOn);

        result.Should().BeNull();
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

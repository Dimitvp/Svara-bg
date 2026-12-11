namespace Svara.Game.Tests.HandScoring;

public sealed class HandScorerStandardTests
{
    private readonly IHandScorer _sut = new HandScorer();

    private static readonly TableRules DefaultRules = TableRules.Default;

    private static readonly TableRules TwoSevensOff =
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: false);

    [Fact]
    public void Returns_ThreeCard_Flush_When_All_Same_Suit()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Hearts, Rank.Queen),
            Card.Of(Suit.Hearts, Rank.Nine));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(29); // 10 + 10 + 9
    }

    [Fact]
    public void Returns_TwoAces_When_No_Flush_Possible()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.TwoAces);
        result.Score.Should().Be(22);
    }

    [Fact]
    public void Returns_TwoAces_Even_When_A_Coincidental_Flush_Also_Exists()
    {
        // Regression test: reported live as a real-money incident — a player with Two
        // Aces (22, the correct combination) lost a showdown to an opponent's 21-point
        // flush, because the evaluator chain returned the FIRST matching combination
        // (Flush ran before TwoAces) instead of the objectively best one. Here 7♦+A♦
        // coincidentally forms an 18-point diamond flush, but Two Aces (22) must win —
        // per svara-rules.md §4.3, two Aces "always combine, regardless of suit".
        var cards = Hand(
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Clubs,    Rank.Ace));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.TwoAces);
        result.Score.Should().Be(22);
    }

    [Fact]
    public void Returns_TwoSevens_Even_When_A_Coincidental_Flush_Also_Exists()
    {
        // The exact example from svara-rules.md §7: "7♠ 7♦ 10♦ → Two Sevens (7♠+7♦,
        // beats same-suit 7♦+10♦=17) → 23 pts". Same evaluator-priority bug as above.
        var cards = Hand(
            Card.Of(Suit.Spades,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Ten));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.TwoSevens);
        result.Score.Should().Be(23);
    }

    [Fact]
    public void Returns_ThreeAces_When_Three_Aces()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.Ace));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.ThreeAces);
        result.Score.Should().Be(33);
    }

    [Fact]
    public void Returns_ThreeOfAKind_For_Three_Kings()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(30);
    }

    [Fact]
    public void Returns_TwoSevens_When_Option_On()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.TwoSevens);
        result.Score.Should().Be(23);
    }

    [Fact]
    public void Returns_HighCard_For_TwoSevens_When_Option_Off()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.King));

        var result = _sut.Score(cards, TwoSevensOff);

        result.Type.Should().Be(CombinationType.HighCard);
        result.Score.Should().Be(10); // King = 10 pts
    }

    [Fact]
    public void Returns_HighCard_When_No_Combination()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Spades,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.Nine));

        var result = _sut.Score(cards, DefaultRules);

        result.Type.Should().Be(CombinationType.HighCard);
        result.Score.Should().Be(11); // Ace = 11 pts
    }

    [Fact]
    public void Throws_ArgumentException_When_Cards_Count_Is_Not_Three()
    {
        var cards = new List<Card> { Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Spades, Rank.King) };

        var act = () => _sut.Score(cards, DefaultRules);

        act.Should().Throw<ArgumentException>()
           .WithParameterName("cards");
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

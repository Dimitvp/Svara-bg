namespace Svara.Game.Tests.HandScoring;

public sealed class ThreeSevensEvaluatorTests
{
    private readonly ThreeSevensEvaluator _sut = new();

    private static readonly TableRules VariantA =
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true);

    private static readonly TableRules VariantB =
        TableRules.Create(ThreeSevensVariant.AcesBeat, twoSevensEnabled: true);

    private static readonly TableRules VariantC =
        TableRules.Create(ThreeSevensVariant.Standard, twoSevensEnabled: false);

    private static readonly Card SevenH = Card.Of(Suit.Hearts,   Rank.Seven);
    private static readonly Card SevenD = Card.Of(Suit.Diamonds, Rank.Seven);
    private static readonly Card SevenS = Card.Of(Suit.Spades,   Rank.Seven);

    [Fact]
    public void Returns_ThreeSevens_At_34pts_For_Variant_A()
    {
        var cards = Hand(SevenH, SevenD, SevenS);

        var result = _sut.TryEvaluate(cards, VariantA);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(34m);
    }

    [Fact]
    public void Returns_ThreeSevens_At_32point5pts_For_Variant_B()
    {
        var cards = Hand(SevenH, SevenD, SevenS);

        var result = _sut.TryEvaluate(cards, VariantB);

        result!.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(32.5m);
    }

    [Fact]
    public void Returns_ThreeSevens_At_21pts_For_Variant_C_Plain_Sevens()
    {
        var cards = Hand(SevenH, SevenD, SevenS);

        var result = _sut.TryEvaluate(cards, VariantC);

        result!.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(21m); // 7 + 7 + 7
    }

    [Fact]
    public void Returns_ThreeSevens_At_25pts_For_Variant_C_With_Chechak()
    {
        // Rules Section 5, Variant C: Chechak (11 pts) + two plain Sevens (7 pts each) = 25 pts
        var chechak = Card.Of(Suit.Clubs, Rank.Seven);
        var cards   = Hand(chechak, SevenH, SevenD);

        var result = _sut.TryEvaluate(cards, VariantC);

        result!.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(25m); // 11 + 7 + 7
    }

    [Fact]
    public void Returns_Null_When_Not_Three_Sevens()
    {
        var cards = Hand(
            SevenH,
            SevenD,
            Card.Of(Suit.Spades, Rank.King));

        // _next is unset — PassToNext returns null, proving this node correctly passes through
        var result = _sut.TryEvaluate(cards, VariantA);

        result.Should().BeNull();
    }

    [Fact]
    public void Chechak_Counts_As_Seven_For_ThreeSevens()
    {
        // Chechak (7♣) has Rank.Seven — all three cards have Rank.Seven
        var chechak = Card.Of(Suit.Clubs, Rank.Seven);
        var cards   = Hand(chechak, SevenH, SevenD);

        var result = _sut.TryEvaluate(cards, VariantA);

        result!.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(34m);
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

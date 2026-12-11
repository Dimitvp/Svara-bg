namespace Svara.Game.Tests.HandScoring;

public sealed class HandScorerChechakTests
{
    private readonly IHandScorer _sut = new HandScorer();

    private static readonly TableRules VariantA =
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true);

    private static readonly TableRules VariantB =
        TableRules.Create(ThreeSevensVariant.AcesBeat, twoSevensEnabled: true);

    private static readonly TableRules VariantC =
        TableRules.Create(ThreeSevensVariant.Standard, twoSevensEnabled: false);

    private static readonly Card Chechak = Card.Of(Suit.Clubs,    Rank.Seven);
    private static readonly Card AceH    = Card.Of(Suit.Hearts,   Rank.Ace);
    private static readonly Card AceD    = Card.Of(Suit.Diamonds, Rank.Ace);
    private static readonly Card KingH   = Card.Of(Suit.Hearts,   Rank.King);
    private static readonly Card KingD   = Card.Of(Suit.Diamonds, Rank.King);
    private static readonly Card KingS   = Card.Of(Suit.Spades,   Rank.King);
    private static readonly Card NineH   = Card.Of(Suit.Hearts,   Rank.Nine);
    private static readonly Card SevenH  = Card.Of(Suit.Hearts,   Rank.Seven);
    private static readonly Card SevenD  = Card.Of(Suit.Diamonds, Rank.Seven);

    [Fact]
    public void Returns_ThreeCard_Flush_When_Chechak_Plus_Two_Same_Suit()
    {
        var cards = Hand(Chechak, KingH, NineH);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(30); // 11 + 10 + 9
    }

    [Fact]
    public void Returns_TwoCard_Flush_When_Chechak_Plus_Two_Different_Suits()
    {
        var cards = Hand(Chechak, AceH, KingS);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(22); // 11 + 11 — Chechak joins Ace
    }

    [Fact]
    public void Returns_ThreeAces_When_Chechak_Plus_Two_Aces()
    {
        // Chechak + A♥ + A♦ — same rank (Ace), so ChechakFlushEvaluator skips,
        // ChechakThreeOfAKindEvaluator skips Aces, ThreeAcesEvaluator scores it
        var cards = Hand(Chechak, AceH, AceD);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeAces);
        result.Score.Should().Be(33);
    }

    [Fact]
    public void Returns_ThreeOfAKind_When_Chechak_Plus_Two_Kings()
    {
        var cards = Hand(Chechak, KingH, KingD);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(31); // 10 + 10 + 11 (Chechak)
    }

    [Fact]
    public void Returns_ThreeOfAKind_Not_Flush_When_Pair_Card_Shares_Suit_With_Chechak()
    {
        // Regression: K♣ K♥ 7♣ — StandardFlushEvaluator used to group K♣+7♣ as a 21-pt
        // club flush. Chechak must be excluded from standard suit grouping; the hand is trips.
        var kingC = Card.Of(Suit.Clubs, Rank.King);
        var cards = Hand(Chechak, kingC, KingH);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(31); // 10 + 10 + 11
    }

    [Fact]
    public void Returns_ThreeSevens_VariantA_When_Chechak_Plus_Two_Sevens()
    {
        var cards = Hand(Chechak, SevenH, SevenD);

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(34m);
    }

    [Fact]
    public void Returns_ThreeSevens_VariantB_When_Chechak_Plus_Two_Sevens()
    {
        var cards = Hand(Chechak, SevenH, SevenD);

        var result = _sut.Score(cards, VariantB);

        result.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(32.5m);
    }

    [Fact]
    public void Returns_ThreeSevens_VariantC_When_Chechak_Plus_Two_Sevens()
    {
        var cards = Hand(Chechak, SevenH, SevenD);

        var result = _sut.Score(cards, VariantC);

        result.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(25m); // 11 (Chechak) + 7 + 7 — rules Section 5 Variant C
    }

    [Fact]
    public void Returns_ThreeSevens_For_Three_Plain_Sevens_VariantA()
    {
        var cards = Hand(
            Card.Of(Suit.Hearts,   Rank.Seven),
            Card.Of(Suit.Diamonds, Rank.Seven),
            Card.Of(Suit.Spades,   Rank.Seven));

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeSevens);
        result.Score.Should().Be(34m);
    }

    [Fact]
    public void Returns_ThreeAces_For_Three_Plain_Aces()
    {
        var cards = Hand(AceH, AceD, Card.Of(Suit.Spades, Rank.Ace));

        var result = _sut.Score(cards, VariantA);

        result.Type.Should().Be(CombinationType.ThreeAces);
        result.Score.Should().Be(33);
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

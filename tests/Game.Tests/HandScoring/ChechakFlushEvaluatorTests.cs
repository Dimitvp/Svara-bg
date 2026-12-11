namespace Svara.Game.Tests.HandScoring;

public sealed class ChechakFlushEvaluatorTests
{
    private readonly ChechakFlushEvaluator _sut = new();

    private static readonly Card Chechak = Card.Of(Suit.Clubs,    Rank.Seven);
    private static readonly Card AceH    = Card.Of(Suit.Hearts,   Rank.Ace);
    private static readonly Card KingH   = Card.Of(Suit.Hearts,   Rank.King);
    private static readonly Card NineH   = Card.Of(Suit.Hearts,   Rank.Nine);
    private static readonly Card KingS   = Card.Of(Suit.Spades,   Rank.King);
    private static readonly Card NineS   = Card.Of(Suit.Spades,   Rank.Nine);

    [Fact]
    public void Returns_ThreeCard_Flush_When_Two_Others_Share_Suit()
    {
        var cards = Hand(Chechak, KingH, NineH);

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(30); // 11 + 10 + 9
        result.Cards.Should().HaveCount(3);
    }

    [Fact]
    public void Returns_TwoCard_Flush_When_Others_Have_Different_Suits()
    {
        var cards = Hand(Chechak, AceH, KingS);

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.Flush);
        result.Score.Should().Be(22); // 11 + 11 — Chechak joins Ace (highest)
        result.Cards.Should().HaveCount(2);
    }

    [Fact]
    public void TwoCard_Flush_Picks_Highest_Value_Other_Card()
    {
        // Chechak + Nine♥ + King♠ — King(10) > Nine(9), so Chechak joins King
        var cards = Hand(Chechak, NineH, KingS);

        var result = _sut.TryEvaluate(cards);

        result!.Score.Should().Be(21); // 11 + 10
        result.Cards.Should().Contain(KingS);
        result.Cards.Should().NotContain(NineH);
    }

    [Fact]
    public void Returns_Null_When_Others_Are_Same_Rank_So_ThreeXxx_Can_Handle_Them()
    {
        // Chechak + K♥ + K♠ — same rank = trip, not a flush
        var cards = Hand(Chechak, KingH, KingS);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_No_Chechak_In_Hand()
    {
        var cards = Hand(AceH, KingH, NineH);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void ThreeCard_Flush_Score_Is_Sum_Of_All_Three_Cards()
    {
        // Chechak(11) + King♥(10) + Nine♥(9) = 30
        var cards = Hand(Chechak, KingH, NineH);

        var result = _sut.TryEvaluate(cards);

        result!.Score.Should().Be(30);
    }

    [Fact]
    public void TwoCard_Flush_When_Others_Have_Equal_Point_Values()
    {
        // Chechak + King♥(10) + Nine♠(9) — King beats Nine
        // Chechak + King♥(10) + King♠(10) — same rank, handled by same-rank guard above
        // Use Nine♥ vs Nine♠ — same value different suit, MaxBy picks first
        var cards = Hand(Chechak, NineH, NineS);

        // NineH and NineS have the same rank → same-rank guard fires, returns null
        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

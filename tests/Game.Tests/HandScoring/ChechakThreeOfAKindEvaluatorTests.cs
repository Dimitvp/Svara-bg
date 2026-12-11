namespace Svara.Game.Tests.HandScoring;

public sealed class ChechakThreeOfAKindEvaluatorTests
{
    private readonly ChechakThreeOfAKindEvaluator _sut = new();

    private static readonly Card Chechak = Card.Of(Suit.Clubs,    Rank.Seven);
    private static readonly Card KingH   = Card.Of(Suit.Hearts,   Rank.King);
    private static readonly Card KingD   = Card.Of(Suit.Diamonds, Rank.King);
    private static readonly Card AceH    = Card.Of(Suit.Hearts,   Rank.Ace);
    private static readonly Card AceD    = Card.Of(Suit.Diamonds, Rank.Ace);
    private static readonly Card SevenH  = Card.Of(Suit.Hearts,   Rank.Seven);
    private static readonly Card SevenD  = Card.Of(Suit.Diamonds, Rank.Seven);
    private static readonly Card NineH   = Card.Of(Suit.Hearts,   Rank.Nine);

    [Fact]
    public void Returns_ThreeOfAKind_When_Chechak_Plus_Two_Kings()
    {
        var cards = Hand(Chechak, KingH, KingD);

        var result = _sut.TryEvaluate(cards);

        result.Should().NotBeNull();
        result!.Type.Should().Be(CombinationType.ThreeOfAKind);
        result.Score.Should().Be(31); // 10 + 10 + 11 (Chechak)
    }

    [Fact]
    public void Returns_Null_For_Two_Aces_So_ThreeAcesEvaluator_Can_Handle_Them()
    {
        var cards = Hand(Chechak, AceH, AceD);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_For_Two_Sevens_So_ThreeSevensEvaluator_Can_Handle_Them()
    {
        var cards = Hand(Chechak, SevenH, SevenD);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_Others_Are_Different_Ranks()
    {
        var cards = Hand(Chechak, KingH, NineH);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Returns_Null_When_No_Chechak_In_Hand()
    {
        var cards = Hand(KingH, KingD, NineH);

        var result = _sut.TryEvaluate(cards);

        result.Should().BeNull();
    }

    [Fact]
    public void Score_Is_Two_Pair_Cards_Plus_Chechak_Eleven()
    {
        // Nine = 9 pts each, Chechak = 11 pts → 9 + 9 + 11 = 29
        var nineD = Card.Of(Suit.Diamonds, Rank.Nine);
        var cards = Hand(Chechak, NineH, nineD);

        var result = _sut.TryEvaluate(cards);

        result!.Score.Should().Be(29); // 9 + 9 + 11
    }

    private static IReadOnlyList<Card> Hand(Card c1, Card c2, Card c3) => [c1, c2, c3];
}

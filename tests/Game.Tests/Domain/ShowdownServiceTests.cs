namespace Svara.Game.Tests.Domain;

public sealed class ShowdownServiceTests
{
    private readonly IShowdownService _sut = new ShowdownService(new HandScorer());
    private static readonly TableRules Rules = TableRules.Default;

    private static Seat ActiveSeat(PlayerId playerId, Card c1, Card c2, Card c3)
    {
        var seat = new Seat(playerId, 0, 100m);
        seat.ReceiveHand([c1, c2, c3]);
        return seat;
    }

    [Fact]
    public void Single_Active_Seat_Wins()
    {
        var player = PlayerId.New();
        var seat   = ActiveSeat(player,
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Spades,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.Nine));

        var result = _sut.Evaluate([seat], Rules);

        result.IsSvarka.Should().BeFalse();
        result.Winners.Should().ContainSingle().Which.Should().Be(player);
    }

    [Fact]
    public void Higher_Score_Hand_Wins()
    {
        var winner = PlayerId.New();
        var loser  = PlayerId.New();

        var winnerSeat = ActiveSeat(winner,
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.Ace));  // ThreeAces = 33

        var loserSeat = ActiveSeat(loser,
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Spades,   Rank.King)); // ThreeOfAKind = 30

        var result = _sut.Evaluate([winnerSeat, loserSeat], Rules);

        result.IsSvarka.Should().BeFalse();
        result.Winners.Should().ContainSingle().Which.Should().Be(winner);
        result.WinningHand.Score.Should().Be(33);
    }

    [Fact]
    public void Equal_Score_Is_Svarka()
    {
        var player1 = PlayerId.New();
        var player2 = PlayerId.New();

        // Both flush at 29 pts: K♥ Q♥ 9♥
        var seat1 = ActiveSeat(player1,
            Card.Of(Suit.Hearts, Rank.King),
            Card.Of(Suit.Hearts, Rank.Queen),
            Card.Of(Suit.Hearts, Rank.Nine));

        var seat2 = ActiveSeat(player2,
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Diamonds, Rank.Queen),
            Card.Of(Suit.Diamonds, Rank.Nine));

        var result = _sut.Evaluate([seat1, seat2], Rules);

        result.IsSvarka.Should().BeTrue();
        result.Winners.Should().HaveCount(2);
        result.Winners.Should().Contain(player1);
        result.Winners.Should().Contain(player2);
    }

    [Fact]
    public void Three_Players_Two_Tie_Is_Svarka()
    {
        var player1 = PlayerId.New();
        var player2 = PlayerId.New();
        var player3 = PlayerId.New();

        var seat1 = ActiveSeat(player1,
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Spades,   Rank.Ace)); // ThreeAces = 33

        var seat2 = ActiveSeat(player2,
            Card.Of(Suit.Hearts,   Rank.Ace),
            Card.Of(Suit.Diamonds, Rank.Ace),
            Card.Of(Suit.Clubs,    Rank.Ace)); // ThreeAces = 33

        var seat3 = ActiveSeat(player3,
            Card.Of(Suit.Hearts,   Rank.King),
            Card.Of(Suit.Diamonds, Rank.King),
            Card.Of(Suit.Spades,   Rank.King)); // ThreeOfAKind = 30

        var result = _sut.Evaluate([seat1, seat2, seat3], Rules);

        result.IsSvarka.Should().BeTrue();
        result.Winners.Should().HaveCount(2);
        result.Winners.Should().Contain(player1);
        result.Winners.Should().Contain(player2);
        result.Winners.Should().NotContain(player3);
    }

    [Fact]
    public void Throws_When_No_Active_Seats()
    {
        var act = () => _sut.Evaluate([], Rules);

        act.Should().Throw<ArgumentException>().WithParameterName("activeSeats");
    }
}

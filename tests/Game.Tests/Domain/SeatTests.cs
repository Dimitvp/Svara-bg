namespace Svara.Game.Tests.Domain;

public sealed class SeatTests
{
    private static readonly PlayerId Player = PlayerId.New();

    private static Seat NewSeat(decimal chips = 100m) => new(Player, 0, chips);

    private static IReadOnlyList<Card> AnyHand() =>
    [
        Card.Of(Suit.Hearts,   Rank.Ace),
        Card.Of(Suit.Diamonds, Rank.King),
        Card.Of(Suit.Spades,   Rank.Nine)
    ];

    [Fact]
    public void New_Seat_Has_Waiting_Status()
    {
        NewSeat().Status.Should().Be(SeatStatus.Waiting);
    }

    [Fact]
    public void ReceiveHand_Sets_Hand_And_Activates_Seat()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());

        seat.Hand.Should().HaveCount(3);
        seat.Status.Should().Be(SeatStatus.Active);
        seat.IsActive.Should().BeTrue();
    }

    [Fact]
    public void ReceiveHand_Throws_For_Wrong_Card_Count()
    {
        var seat = NewSeat();
        var act  = () => seat.ReceiveHand([Card.Of(Suit.Hearts, Rank.Ace)]);

        act.Should().Throw<ArgumentException>().WithParameterName("cards");
    }

    [Fact]
    public void PlaceBet_Deducts_Chips()
    {
        var seat = NewSeat(chips: 100m);
        seat.PlaceBet(30m);

        seat.Chips.Should().Be(70m);
    }

    [Fact]
    public void PlaceBet_Throws_When_Insufficient_Chips()
    {
        var seat = NewSeat(chips: 10m);
        var act  = () => seat.PlaceBet(50m);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void PlaceBet_Throws_For_Non_Positive_Amount()
    {
        var act = () => NewSeat().PlaceBet(0m);

        act.Should().Throw<ArgumentException>().WithParameterName("amount");
    }

    [Fact]
    public void Fold_Changes_Status_To_Folded()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.Fold();

        seat.Status.Should().Be(SeatStatus.Folded);
        seat.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Fold_Throws_When_Not_Active()
    {
        var seat = NewSeat(); // Waiting status
        var act  = () => seat.Fold();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void CollectWinnings_Adds_Chips()
    {
        var seat = NewSeat(chips: 50m);
        seat.CollectWinnings(100m);

        seat.Chips.Should().Be(150m);
    }

    [Fact]
    public void ResetForNewRound_Clears_Hand_And_Resets_Status()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.ResetForNewRound();

        seat.Hand.Should().BeNull();
        seat.Status.Should().Be(SeatStatus.Waiting);
    }

    [Fact]
    public void RevealCards_SetsCardsRevealed_True()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.RevealCards();

        seat.CardsRevealed.Should().BeTrue();
    }

    [Fact]
    public void RevealCards_Throws_WhenNoHand()
    {
        var seat = NewSeat();
        var act  = () => seat.RevealCards();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RevealCards_Throws_WhenFolded()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.Fold();
        var act = () => seat.RevealCards();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ResetForNewRound_ClearsCardsRevealed()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.RevealCards();
        seat.ResetForNewRound();

        seat.CardsRevealed.Should().BeFalse();
    }

    [Fact]
    public void DeclineReveal_SetsRevealDeclined_True()
    {
        var seat = NewSeat();
        seat.DeclineReveal();

        seat.RevealDeclined.Should().BeTrue();
    }

    [Fact]
    public void ResetForNewRound_ClearsRevealDeclined()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.DeclineReveal();
        seat.ResetForNewRound();

        seat.RevealDeclined.Should().BeFalse();
    }

    [Fact]
    public void ResetForNewRound_Sets_Out_When_No_Chips()
    {
        var seat = NewSeat(chips: 10m);
        seat.PlaceBet(10m); // drain chips
        seat.ResetForNewRound();

        seat.Status.Should().Be(SeatStatus.Out);
    }

    [Fact]
    public void DeclareLight_Sets_Status_To_Light_And_Returns_All_Chips()
    {
        var seat = NewSeat(chips: 60m);
        seat.ReceiveHand(AnyHand());

        var allIn = seat.DeclareLight();

        allIn.Should().Be(60m);
        seat.Chips.Should().Be(0m);
        seat.Status.Should().Be(SeatStatus.Light);
        seat.IsActive.Should().BeTrue();
    }

    [Fact]
    public void DeclareLight_Throws_When_Not_Active()
    {
        var seat = NewSeat(); // Waiting status
        var act  = () => seat.DeclareLight();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Constructor_Throws_For_Invalid_Position()
    {
        var act = () => new Seat(Player, 9, 100m);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("position");
    }

    [Fact]
    public void Constructor_Throws_For_Non_Positive_Chips()
    {
        var act = () => new Seat(Player, 0, 0m);

        act.Should().Throw<ArgumentException>().WithParameterName("chips");
    }

    [Fact]
    public void Seat_Is_Abandoned_After_Enough_Unanswered_Start_Votes_In_A_Row()
    {
        var seat = NewSeat();

        for (var i = 1; i < Seat.MaxUnansweredStartVotes; i++) seat.MissStartVote();
        seat.IsAbandoned.Should().BeFalse();

        seat.MissStartVote();
        seat.IsAbandoned.Should().BeTrue();
    }

    [Fact]
    public void Answering_A_Start_Vote_Restarts_The_Unanswered_Streak()
    {
        var seat = NewSeat();
        for (var i = 1; i < Seat.MaxUnansweredStartVotes; i++) seat.MissStartVote();

        seat.AnswerStartVote();
        seat.MissStartVote();

        seat.UnansweredStartVotes.Should().Be(1);
        seat.IsAbandoned.Should().BeFalse();
    }
}

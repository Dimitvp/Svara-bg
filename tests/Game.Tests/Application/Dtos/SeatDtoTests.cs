namespace Svara.Game.Tests.Application.Dtos;

public sealed class SeatDtoTests
{
    private static readonly PlayerId Player = PlayerId.New();

    private static Seat NewSeat(decimal chips = 100m) => new(Player, 0, chips);

    /// <summary>Only a seat in the hand (Active/Light) can become Disconnected.</summary>
    private static Seat DisconnectedSeat()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.SetDisconnected();
        return seat;
    }

    private static IReadOnlyList<Card> AnyHand() =>
    [
        Card.Of(Suit.Hearts,   Rank.Ace),
        Card.Of(Suit.Diamonds, Rank.King),
        Card.Of(Suit.Spades,   Rank.Nine)
    ];

    [Fact]
    public void From_Hides_Hand_When_Folded_After_Being_Revealed()
    {
        // A player can legitimately call RevealCards() while still Active
        // (e.g. TimedChoiceReveal), then Fold() afterwards — Fold() only
        // requires Status == Active and does not clear CardsRevealed.
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.RevealCards();
        seat.Fold();

        seat.CardsRevealed.Should().BeTrue();
        seat.Status.Should().Be(SeatStatus.Folded);

        var dto = SeatDto.From(seat);

        dto.RevealedCards.Should().BeNull();
    }

    [Fact]
    public void From_Shows_Hand_When_Revealed_And_Still_Active()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.RevealCards();

        var dto = SeatDto.From(seat);

        dto.RevealedCards.Should().HaveCount(3);
    }

    [Fact]
    public void From_Shows_Hand_When_Light()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.DeclareLight();

        var dto = SeatDto.From(seat);

        dto.RevealedCards.Should().HaveCount(3);
    }

    [Fact]
    public void From_Hides_Hand_When_Folded_Without_Reveal()
    {
        var seat = NewSeat();
        seat.ReceiveHand(AnyHand());
        seat.Fold();

        var dto = SeatDto.From(seat);

        dto.RevealedCards.Should().BeNull();
    }

    [Fact]
    public void From_Has_No_Grace_Countdown_While_Connected()
    {
        var dto = SeatDto.From(NewSeat());

        dto.DisconnectGraceSecondsRemaining.Should().BeNull();
    }

    [Fact]
    public void From_Counts_Down_The_Grace_Period_Of_A_Disconnected_Seat()
    {
        var seat = DisconnectedSeat();

        var dto = SeatDto.From(seat, seat.DisconnectedAt!.Value.AddSeconds(10.2));

        // 30 s grace − 10.2 s elapsed, rounded up to whole seconds.
        dto.DisconnectGraceSecondsRemaining.Should().Be(20);
    }

    [Fact]
    public void From_Never_Reports_A_Negative_Grace_Countdown()
    {
        var seat = DisconnectedSeat();

        var dto = SeatDto.From(seat, seat.DisconnectedAt!.Value.AddMinutes(5));

        dto.DisconnectGraceSecondsRemaining.Should().Be(0);
    }

    [Fact]
    public void From_Clears_The_Grace_Countdown_After_Reconnect()
    {
        var seat = DisconnectedSeat();
        seat.SetReconnected();

        var dto = SeatDto.From(seat);

        dto.DisconnectGraceSecondsRemaining.Should().BeNull();
    }
}

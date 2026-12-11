namespace Svara.Game.Tests.Domain;

/// <summary>
/// A player leaving mid-hand (a click on "Напусни", the disconnect grace period running out, a kick)
/// must never leave the turn with them. Seen in prod 2026-10-24: a guest dropped on their turn in a
/// three-way hand, the seat was removed, but the round still named them as the current actor, so the
/// table waited for a player who was no longer there for 7 days.
/// Four players; dealer = seat 0 (p1), so the turn order is p2, p3, p4, p1. Ante 10.
/// </summary>
public sealed class TableLeaveMidHandTests
{
    private readonly Table    _table;
    private readonly PlayerId _p1 = PlayerId.New();
    private readonly PlayerId _p2 = PlayerId.New();
    private readonly PlayerId _p3 = PlayerId.New();
    private readonly PlayerId _p4 = PlayerId.New();

    public TableLeaveMidHandTests()
    {
        _table = new Table(TableRules.Default, new ShowdownService(new HandScorer()), PlayerId.New());
        _table.Join(_p1, 500m);
        _table.Join(_p2, 500m);
        _table.Join(_p3, 500m);
        _table.Join(_p4, 500m);
    }

    private Seat SeatOf(PlayerId playerId) => _table.Seats.First(s => s.PlayerId == playerId);

    private Round DealHand()
    {
        var seats = _table.Seats.ToList();
        var round = _table.StartRound();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        return round;
    }

    private Round DealHandToNormalBet()
    {
        var round = DealHand();
        round.EndBlindBetting(_p2);
        return round;
    }

    [Fact]
    public void Current_Actor_Leaving_In_NormalBet_Passes_The_Turn_On()
    {
        var round = DealHandToNormalBet();
        round.CurrentActorId.Should().Be(_p2);

        _table.Leave(_p2);

        round.CurrentActorId.Should().Be(_p3);
        round.AutoWinnerId.Should().BeNull("three players are still in the hand");
    }

    [Fact]
    public void Player_Leaving_Before_Their_Turn_Is_Skipped_When_It_Comes()
    {
        var round = DealHandToNormalBet();

        _table.Leave(_p3);
        round.PlaceBet(SeatOf(_p2), BetAction.Call, 0m);

        round.CurrentActorId.Should().Be(_p4);
    }

    [Fact]
    public void Current_Actor_Leaving_With_Only_Checks_Left_Ends_Betting()
    {
        var round = DealHandToNormalBet();
        round.PlaceBet(SeatOf(_p2), BetAction.Call, 0m);
        round.PlaceBet(SeatOf(_p3), BetAction.Call, 0m);
        round.PlaceBet(SeatOf(_p4), BetAction.Call, 0m);
        round.CurrentActorId.Should().Be(_p1);

        _table.Leave(_p1);

        round.CurrentActorId.Should().BeNull();
        round.IsBettingComplete.Should().BeTrue();
    }

    [Fact]
    public void Disconnected_Current_Actor_Leaving_Passes_The_Turn_On()
    {
        var round = DealHandToNormalBet();
        SeatOf(_p2).SetDisconnected();

        _table.Leave(_p2);

        round.CurrentActorId.Should().Be(_p3);
    }

    [Fact]
    public void Current_Actor_Leaving_In_BlindBet_Passes_The_Turn_On()
    {
        var round = DealHand();
        round.CurrentActorId.Should().Be(_p2);

        _table.Leave(_p2);

        round.Phase.Should().Be(RoundPhase.BlindBet);
        round.CurrentActorId.Should().Be(_p3);
    }

    [Fact]
    public void Player_Leaving_In_BlindBet_Is_Skipped_In_The_Blind_Rotation()
    {
        var round = DealHand();

        _table.Leave(_p3);
        round.PlaceBlindBet(SeatOf(_p2), 10m);

        round.CurrentActorId.Should().Be(_p4);
    }

    [Fact]
    public void A_Disconnected_Current_Actor_Can_Be_Folded_By_The_Turn_Timeout()
    {
        var round = DealHandToNormalBet();
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 20m);
        SeatOf(_p3).SetDisconnected();

        round.PlaceBet(SeatOf(_p3), BetAction.Fold, 0m);

        SeatOf(_p3).Status.Should().Be(SeatStatus.Folded);
        round.CurrentActorId.Should().Be(_p4);
    }
}

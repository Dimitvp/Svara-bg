namespace Svara.Game.Tests.Domain;

/// <summary>
/// S1: voiding the hand in progress (Game shutting down) gives every seated player exactly their
/// stack at hand start — no winner is decided, no chip is created or lost.
/// Three players; dealer = seat 0 (p1), so the turn order is p2, p3, p1. Ante 10.
/// </summary>
public sealed class TableVoidHandTests
{
    private readonly SpyShowdownService _showdown = new(new HandScorer());
    private readonly Table   _table;
    private readonly PlayerId _p1 = PlayerId.New();
    private readonly PlayerId _p2 = PlayerId.New();
    private readonly PlayerId _p3 = PlayerId.New();

    public TableVoidHandTests()
    {
        _table = new Table(TableRules.Default, _showdown, PlayerId.New());
        _table.Join(_p1, 500m);
        _table.Join(_p2, 500m);
        _table.Join(_p3, 300m);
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

    private static void EveryoneCallsOrChecks(Round round, IReadOnlyList<Seat> seats)
    {
        while (round.CurrentActorId.HasValue)
            round.PlaceBet(seats.First(s => s.PlayerId == round.CurrentActorId!.Value), BetAction.Call, 0m);
    }

    /// <summary>What each player gets from voiding now, keyed by player.</summary>
    private Dictionary<PlayerId, decimal> Void() =>
        _table.VoidHandAndEmpty().ToDictionary(s => s.PlayerId, s => s.Amount);

    private void ExpectBackTo(Dictionary<PlayerId, decimal> refunds, decimal p1, decimal p2, decimal p3)
    {
        refunds.Should().BeEquivalentTo(new Dictionary<PlayerId, decimal> { [_p1] = p1, [_p2] = p2, [_p3] = p3 });
        _table.Seats.Should().BeEmpty("a voided table is emptied");
        _table.CurrentRound.Should().BeNull();
    }

    [Fact]
    public void Between_Hands_Everyone_Gets_Their_Stack()
    {
        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Mid_Blind_Returns_Antes_And_Blind_Bets()
    {
        var round = DealHand();
        round.PlaceBlindBet(SeatOf(_p2), 10m);
        round.PlaceBlindBet(SeatOf(_p3), 20m);

        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Mid_Bet_Returns_Every_Call()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 40m);
        round.PlaceBet(SeatOf(_p3), BetAction.Call, 0m);

        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void After_A_Re_Raise_And_A_Fold_Everyone_Still_Gets_Their_Hand_Start_Stack()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 40m);
        round.PlaceBet(SeatOf(_p3), BetAction.Raise, 100m);
        round.PlaceBet(SeatOf(_p1), BetAction.Fold, 0m);

        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Svarka_Pending_Returns_The_Tied_Hand_Contributions()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 40m);
        EveryoneCallsOrChecks(round, _table.Seats.ToList());
        _showdown.ForceNextTieBetween(_p1, _p2);
        round.Showdown(_table.Seats.Where(s => s.IsActive).ToList(), TableRules.Default);
        round.Phase.Should().Be(RoundPhase.Svarka);

        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Svarka_Continuation_Goes_Back_To_Before_The_First_Hand_Of_The_Chain()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        EveryoneCallsOrChecks(round, _table.Seats.ToList());
        _showdown.ForceNextTieBetween(_p1, _p2);
        round.Showdown(_table.Seats.Where(s => s.IsActive).ToList(), TableRules.Default);

        // p3 buys into the Svarka (pot 30 → fee 15); the new round resets every seat's own wager.
        _table.ContinueSvarka([_p1, _p2], [_p3]);
        SeatOf(_p3).Chips.Should().Be(275m);

        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Svetlo_Declared_Returns_The_All_In()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 400m);
        round.DeclareLightBet(SeatOf(_p3)); // 290 left, cannot cover 400 → all in

        SeatOf(_p3).Chips.Should().Be(0m);
        ExpectBackTo(Void(), 500m, 500m, 300m);
    }

    [Fact]
    public void Stack_At_Hand_Start_Does_Not_Move_While_The_Hand_Is_Played()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 40m);

        _table.StackAtHandStart(_p2).Should().Be(500m);
        SeatOf(_p2).Chips.Should().Be(450m);
    }

    [Fact]
    public void Completed_Hand_Counts_After_The_Pot_Is_Awarded()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        EveryoneCallsOrChecks(round, _table.Seats.ToList());
        _showdown.ForceNextWinner(_p1);
        round.Showdown(_table.Seats.Where(s => s.IsActive).ToList(), TableRules.Default);

        // Complete but not paid out yet: still voidable, nobody has won anything.
        _table.StackAtHandStart(_p1).Should().Be(500m);

        round.AwardPot([SeatOf(_p1)]);

        ExpectBackTo(Void(), 520m, 490m, 290m);
    }

    [Fact]
    public void A_Svarka_Can_Only_Be_Voided_Or_Awarded_Uncontested_While_It_Is_Pending()
    {
        DealHand();

        var voidIt  = () => _table.VoidSvarka();
        var awardIt = () => _table.AwardSvarkaUncontested(_p1);

        voidIt.Should().Throw<InvalidOperationException>();
        awardIt.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_Player_Who_Left_Mid_Hand_Forfeits_Like_In_Play()
    {
        var round = DealHand();
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(_p2), BetAction.Raise, 40m);
        _table.Leave(_p2);

        var refunds = Void();

        refunds.Should().BeEquivalentTo(new Dictionary<PlayerId, decimal> { [_p1] = 500m, [_p3] = 300m });
    }
}

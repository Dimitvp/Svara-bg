namespace Svara.Game.Tests.Domain;

public sealed class TableTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());
    private readonly PlayerId _creator = PlayerId.New();

    private Table NewTable() => new(TableRules.Default, _showdown, _creator);

    [Fact]
    public void Join_Adds_A_Seat()
    {
        var table  = NewTable();
        var player = PlayerId.New();

        var seat = table.Join(player, 500m);

        table.Seats.Should().ContainSingle();
        seat.PlayerId.Should().Be(player);
        seat.Chips.Should().Be(500m);
    }

    [Fact]
    public void Join_Assigns_Sequential_Positions()
    {
        var table = NewTable();

        var seat1 = table.Join(PlayerId.New(), 100m);
        var seat2 = table.Join(PlayerId.New(), 100m);

        seat1.Position.Should().Be(0);
        seat2.Position.Should().Be(1);
    }

    [Fact]
    public void Join_Throws_When_Table_Is_Full()
    {
        var table = NewTable();
        for (var i = 0; i < 9; i++)
            table.Join(PlayerId.New(), 100m);

        var act = () => table.Join(PlayerId.New(), 100m);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Join_Throws_When_Player_Already_Seated()
    {
        var table  = NewTable();
        var player = PlayerId.New();
        table.Join(player, 100m);

        var act = () => table.Join(player, 100m);

        act.Should().Throw<InvalidOperationException>();
    }

    // ── E1: minimum buy-in = 5× ante ────────────────────────────────────────────

    [Fact]
    public void Join_Throws_When_Buyin_Below_Five_Times_Ante()
    {
        // Default ante = 10m → minimum buy-in = 50m. A buy-in barely above the ante would let
        // the player go broke after a single hand and force the whole table into Svetlo.
        var table = NewTable();

        var act = () => table.Join(PlayerId.New(), 49m);

        act.Should().Throw<InvalidOperationException>().WithMessage("*5*");
    }

    [Fact]
    public void Join_Succeeds_At_Exactly_Five_Times_Ante()
    {
        var table = NewTable();

        var seat = table.Join(PlayerId.New(), 50m);

        seat.Chips.Should().Be(50m);
    }

    [Fact]
    public void Leave_Removes_Seat()
    {
        var table  = NewTable();
        var player = PlayerId.New();
        table.Join(player, 100m);

        table.Leave(player);

        table.Seats.Should().BeEmpty();
    }

    [Fact]
    public void Leave_Throws_When_Player_Not_Seated()
    {
        var table = NewTable();

        var act = () => table.Leave(PlayerId.New());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void StartRound_Returns_A_Round_In_Ante_Phase()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 100m);
        table.Join(PlayerId.New(), 100m);

        var round = table.StartRound();

        round.Should().NotBeNull();
        round.Phase.Should().Be(RoundPhase.Ante);
        table.CurrentRound.Should().BeSameAs(round);
    }

    [Fact]
    public void StartRound_Throws_With_Fewer_Than_Two_Players()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 100m);

        var act = () => table.StartRound();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void StartRound_Throws_When_Current_Round_Not_Complete()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 100m);
        table.Join(PlayerId.New(), 100m);
        table.StartRound(); // starts a round in Ante phase — not Complete

        var act = () => table.StartRound();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void StartRound_Throws_When_Only_One_Player_Has_Chips()
    {
        // GAME-05: a broke player must not block the round start
        var table  = NewTable();
        var seat1  = table.Join(PlayerId.New(), 100m);
        var seat2  = table.Join(PlayerId.New(), 100m);

        // Drain all chips from seat2 so ResetForNewRound marks it Out
        seat2.PlaceBet(100m);          // drains chips to 0
        seat2.ResetForNewRound();      // Status → Out

        var act = () => table.StartRound();

        act.Should().Throw<InvalidOperationException>().WithMessage("*стотинки*");
    }

    [Fact]
    public void StartRound_Rotates_Dealer_Position()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);

        var round1  = table.StartRound();
        var dealer1 = round1.DealerPosition;

        // Complete round 1 manually.
        // First round: _dealerIndex=0 → dealerPosition=0 → turnOrder=[seats[1], seats[0]]
        // In NormalBet seats[1] acts first.
        var seats = table.Seats.ToList();
        round1.CollectAntes(seats, 10m);
        round1.DealCards(seats);
        round1.EndBlindBetting(round1.CurrentActorId!.Value);
        round1.PlaceBet(seats[1], BetAction.Fold, 0m); // seats[1] is first actor
        var result = round1.Showdown([seats[0]], TableRules.Default);
        round1.AwardPot([seats.First(s => s.PlayerId == result.Winners[0])]);

        var round2  = table.StartRound();
        var dealer2 = round2.DealerPosition;

        dealer2.Should().NotBe(dealer1);
    }

    [Fact]
    public void ContinueSvarka_Throws_When_Not_In_Svarka_Phase()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        table.StartRound(); // Ante phase, not Svarka

        var act = () => table.ContinueSvarka([], []);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ContinueSvarka_Throws_When_No_Current_Round()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);

        var act = () => table.ContinueSvarka([], []);

        act.Should().Throw<InvalidOperationException>();
    }

    // ── AbandonCurrentRound ───────────────────────────────────────────────────

    [Fact]
    public void AbandonCurrentRound_Returns_Zero_When_No_Round()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 100m);
        table.Join(PlayerId.New(), 100m);

        var pot = table.AbandonCurrentRound();

        pot.Should().Be(0m);
        table.CurrentRound.Should().BeNull();
    }

    [Fact]
    public void AbandonCurrentRound_Returns_Zero_When_Round_Is_Complete()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        var round = table.StartRound();
        var seats  = table.Seats.ToList();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        // dealer=0 → seats[1] is first actor; fold to give seats[0] a win without needing a raise
        round.PlaceBet(seats[1], BetAction.Fold, 0m);
        var result = round.Showdown([seats[0]], TableRules.Default);
        round.AwardPot([seats.First(s => s.PlayerId == result.Winners[0])]);

        var pot = table.AbandonCurrentRound();

        pot.Should().Be(0m);
    }

    [Fact]
    public void AbandonCurrentRound_Returns_Pot_And_Nulls_Round()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        var round = table.StartRound();
        var seats  = table.Seats.ToList();
        round.CollectAntes(seats, 10m); // pot = 20m, phase = Dealing

        var pot = table.AbandonCurrentRound();

        pot.Should().Be(20m);
        table.CurrentRound.Should().BeNull();
    }

    [Fact]
    public void AbandonCurrentRound_Is_Idempotent()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        var round = table.StartRound();
        var seats  = table.Seats.ToList();
        round.CollectAntes(seats, 10m);

        var first  = table.AbandonCurrentRound();
        var second = table.AbandonCurrentRound();

        first.Should().Be(20m);
        second.Should().Be(0m);
        table.CurrentRound.Should().BeNull();
    }

    // ── ContinueSvarka seat reset ─────────────────────────────────────────────

    /// <summary>
    /// Sets up a 3-player table in Svarka phase with <paramref name="p1"/>/<paramref name="p2"/>
    /// as tied players and <paramref name="p3"/> as the bystander who didn't fold but is not tied.
    /// </summary>
    private static Table CreateTableInSvarkaPhase(
        out PlayerId p1, out PlayerId p2, out PlayerId p3)
    {
        var spy   = new SpyShowdownService(new HandScorer());
        var table = new Table(TableRules.Default, spy, PlayerId.New());
        p1 = PlayerId.New(); p2 = PlayerId.New(); p3 = PlayerId.New();
        table.Join(p1, 500m);
        table.Join(p2, 500m);
        table.Join(p3, 500m);

        var seats = table.Seats.ToList();
        var round = table.StartRound();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        // Have all 3 players check so IsBettingComplete = true without any folds.
        while (round.CurrentActorId.HasValue)
            round.PlaceBet(seats.First(s => s.PlayerId == round.CurrentActorId!.Value), BetAction.Call, 0m);

        spy.ForceNextTieBetween(p1, p2);
        round.Showdown(seats.Where(s => s.IsActive).ToList(), TableRules.Default); // → Svarka
        return table;
    }

    [Fact]
    public void ContinueSvarka_NonParticipating_Seat_Has_Null_Hand_After_New_Round()
    {
        var table = CreateTableInSvarkaPhase(out var p1, out var p2, out var p3);

        table.ContinueSvarka([p1, p2], []);

        var bystanderSeat = table.Seats.First(s => s.PlayerId == p3);
        bystanderSeat.Hand.Should().BeNull("non-participating seat must not carry stale cards");
        bystanderSeat.CardsRevealed.Should().BeFalse();
    }

    [Fact]
    public void ContinueSvarka_Participating_Seats_Receive_New_Cards()
    {
        var table = CreateTableInSvarkaPhase(out var p1, out var p2, out _);

        var newRound = table.ContinueSvarka([p1, p2], []);

        var s1 = table.Seats.First(s => s.PlayerId == p1);
        var s2 = table.Seats.First(s => s.PlayerId == p2);
        s1.Hand.Should().HaveCount(3, "p1 is a tied participant and must get new cards");
        s2.Hand.Should().HaveCount(3, "p2 is a tied participant and must get new cards");
        newRound.Phase.Should().Be(RoundPhase.BlindBet);
    }

    [Fact]
    public void ContinueSvarka_Throws_When_Joiner_Cannot_Afford_Entry_Fee()
    {
        // 3 players: p1/p2 tie, p3 joins with the 5x-ante minimum (55m) then calls a raise
        // down to just 5m left — pot=150m → entryFee=75m, far beyond p3's remaining 5m.
        var spy   = new SpyShowdownService(new HandScorer());
        var table = new Table(TableRules.Default, spy, PlayerId.New());
        var p1    = PlayerId.New();
        var p2    = PlayerId.New();
        var p3    = PlayerId.New();
        table.Join(p1, 500m);
        table.Join(p2, 500m);
        table.Join(p3, 55m); // 55m - 10m ante = 45m left, whittled down below

        var seats = table.Seats.ToList();
        var round = table.StartRound();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);

        // dealer=0 (p1) → turnOrder=[p2, p3, p1]. p2 raises so p3's covering call drains them
        // to 5m remaining, well under the Svarka entry fee computed below.
        round.PlaceBet(seats.First(s => s.PlayerId == p2), BetAction.Raise, 40m);
        while (round.CurrentActorId.HasValue)
            round.PlaceBet(seats.First(s => s.PlayerId == round.CurrentActorId!.Value), BetAction.Call, 0m);

        spy.ForceNextTieBetween(p1, p2);
        round.Showdown(seats.Where(s => s.IsActive).ToList(), TableRules.Default);

        // Passing p3 as a joiner despite insufficient chips should throw.
        var act = () => table.ContinueSvarka([p1, p2], [p3]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Недостатъчно*");
    }

    [Fact]
    public void StartRound_Resets_All_Seats_For_New_Round()
    {
        var table = NewTable();
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);

        var round = table.StartRound();
        var seats = table.Seats.ToList();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);  // seats are now Active with hands

        // Complete: seats[1] is first actor (dealerPosition=0 → turnOrder=[seats[1], seats[0]])
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[1], BetAction.Fold, 0m);
        var result = round.Showdown([seats[0]], TableRules.Default);
        round.AwardPot([seats.First(s => s.PlayerId == result.Winners[0])]);

        table.StartRound();

        table.Seats.Should().AllSatisfy(s =>
        {
            s.Hand.Should().BeNull();
            s.Status.Should().Be(SeatStatus.Waiting);
        });
    }
}

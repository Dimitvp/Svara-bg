namespace Svara.Game.Tests.Domain;

public sealed class RoundTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());
    private static readonly TableRules Rules = TableRules.Default;

    // dealer=1 → turnOrder=[seats[0], seats[1]] so seats[0] always acts first
    private Round NewRound(List<Seat> seats, int dealer = 1)
        => Round.Begin(dealer, seats, Rules, _showdown);

    private Round NewSvarkaRound(List<Seat> seats, int dealer = 0, Pot? pot = null)
        => Round.BeginSvarka(dealer, seats, pot ?? Pot.Empty(), Rules, _showdown);

    private static Seat NewSeat(int position = 0, decimal chips = 500m)
        => new(PlayerId.New(), position, chips);

    private static Seat SeatFor(PlayerId id, params Seat[] candidates)
        => candidates.First(s => s.PlayerId == id);

    /// <summary>
    /// Drives betting (plain Calls for anyone else) until it's <paramref name="raiser"/>'s turn,
    /// has them Raise so the level lands exactly on <paramref name="target"/>'s remaining chips,
    /// drives Calls again until it's <paramref name="target"/>'s turn, then has
    /// <paramref name="target"/> Call — a legitimate full covering all-in that exhausts them to
    /// precisely 0. <paramref name="raiser"/> must be a seat with a stack far larger than
    /// anything at stake (never the 0-chip trigger itself). Used to set up chained-auto-Svetlo
    /// tests without hand-tracing exact turn-order indices.
    /// </summary>
    private static void DriveToExactCoveringCall(Round round, Seat raiser, Seat target, params Seat[] passthrough)
    {
        while (round.CurrentActorId != raiser.PlayerId)
            round.PlaceBet(SeatFor(round.CurrentActorId!.Value, [.. passthrough, target]), BetAction.Call, 0m);

        var targetLevel = target.ChipsWagered + target.Chips;
        round.PlaceBet(raiser, BetAction.Raise, targetLevel - raiser.ChipsWagered);

        while (round.CurrentActorId != target.PlayerId)
            round.PlaceBet(SeatFor(round.CurrentActorId!.Value, passthrough), BetAction.Call, 0m);

        round.PlaceBet(target, BetAction.Call, 0m);
    }

    private static List<Seat> TwoSeats() =>
    [
        NewSeat(position: 0),
        NewSeat(position: 1)
    ];

    [Fact]
    public void Begins_In_Ante_Phase()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);

        round.Phase.Should().Be(RoundPhase.Ante);
        round.Pot.Total.Should().Be(0m);
    }

    [Fact]
    public void CollectAntes_Adds_To_Pot_And_Advances_To_Dealing()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);

        round.CollectAntes(seats, 10m);

        round.Phase.Should().Be(RoundPhase.Dealing);
        round.Pot.Total.Should().Be(20m); // 2 players × 10
        seats.Should().AllSatisfy(s => s.Chips.Should().Be(490m));
    }

    [Fact]
    public void CollectAntes_Throws_In_Wrong_Phase()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m); // → Dealing

        var act = () => round.CollectAntes(seats, 10m);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DealCards_Gives_Each_Seat_Three_Cards_And_Advances_To_BlindBet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);

        round.DealCards(seats);

        round.Phase.Should().Be(RoundPhase.BlindBet);
        seats.Should().AllSatisfy(s => s.Hand.Should().HaveCount(3));
    }

    [Fact]
    public void PlaceBlindBet_Adds_To_Pot()
    {
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0] acts first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 20m);

        round.Pot.Total.Should().Be(40m); // 20 ante + 20 blind
        seats[0].Chips.Should().Be(470m);
    }

    [Fact]
    public void PlaceBlindBet_Rejects_Wrong_Actor()
    {
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0] acts first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        var act = () => round.PlaceBlindBet(seats[1], 20m); // seats[1] is NOT current actor

        act.Should().Throw<InvalidOperationException>().WithMessage("*твой ред*");
    }

    [Fact]
    public void PlaceBlindBet_Rejects_Amount_Less_Than_Double_Previous()
    {
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0], seats[1] in order
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 20m); // first blind: 20

        var act = () => round.PlaceBlindBet(seats[1], 30m); // must be ≥ 40

        act.Should().Throw<InvalidOperationException>().WithMessage("*40*");
    }

    [Fact]
    public void PlaceBlindBet_Does_Not_Auto_Advance_Before_Cap()
    {
        // Default rules: 2 seats × 2 circles = 4 bets before auto-advance
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 20m); // 1 of 4

        round.Phase.Should().Be(RoundPhase.BlindBet);
    }

    [Fact]
    public void PlaceBlindBet_Auto_Advances_To_NormalBet_When_Cap_Reached()
    {
        // 1 circle × 2 seats = cap of 2 blind bets; dealer=0 → seats[1] acts first
        var rules = TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true, maxBlindCircles: 1);
        var seats = TwoSeats();
        var round = Round.Begin(0, seats, rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[1], 20m); // 1 of 2 (seats[1] first with dealer=0)
        round.PlaceBlindBet(seats[0], 40m); // 2 of 2 → auto-advance

        round.Phase.Should().Be(RoundPhase.NormalBet);
        // Everyone paid blind for the full circle limit → turn wraps back to the
        // original blind starter (seats[1]), who must now act first with cards revealed.
        round.CurrentActorId.Should().Be(seats[1].PlayerId);
    }

    [Fact]
    public void EndBlindBetting_Decliner_Acts_First_In_NormalBet_Not_The_Blind_Starter()
    {
        // Regression test: a player who declines a blind bet mid-circle is "penalized"
        // by having to act first once cards are revealed — the blind starter must NOT
        // regain the first move just because normal betting begins.
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → turn order=[seats[0], seats[1]]
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 20m); // seats[0] bets blind, becomes ineligible for first move
        round.EndBlindBetting(round.CurrentActorId!.Value);            // seats[1] declines (it is their turn)

        round.CurrentActorId.Should().Be(seats[1].PlayerId);
    }

    [Fact]
    public void EndBlindBetting_Decliner_Acts_First_Even_After_A_Blind_Raise()
    {
        // Three players: seats[0] bets blind, seats[1] doubles it, seats[2] declines.
        // seats[2] (the decliner) must act first in NormalBet — not seats[0], the original
        // blind starter, even though seats[0] is first in raw turn order.
        var seats = new List<Seat>
        {
            NewSeat(position: 0),
            NewSeat(position: 1),
            NewSeat(position: 2)
        };
        var round = NewRound(seats, dealer: 2); // turn order=[seats[0], seats[1], seats[2]]
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 20m); // 1st blind
        round.PlaceBlindBet(seats[1], 40m); // doubles
        round.EndBlindBetting(round.CurrentActorId!.Value);            // seats[2] declines

        round.CurrentActorId.Should().Be(seats[2].PlayerId);
    }

    [Fact]
    public void EndBlindBetting_Advances_To_NormalBet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.EndBlindBetting(round.CurrentActorId!.Value);

        round.Phase.Should().Be(RoundPhase.NormalBet);
    }

    [Fact]
    public void PlaceBet_Fold_Sets_Seat_To_Folded()
    {
        // dealer=0 → seats[1] acts first in NormalBet; raise to give seats[0] a non-zero callAmount
        var seats = TwoSeats();
        var round = NewRound(seats, dealer: 0);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);

        round.PlaceBet(seats[1], BetAction.Raise, 20m); // seats[1] raises → callAmount for seats[0] > 0
        round.PlaceBet(seats[0], BetAction.Fold, 0m);   // callAmount > 0 → actual fold, not check

        seats[0].Status.Should().Be(SeatStatus.Folded);
        round.Phase.Should().Be(RoundPhase.NormalBet);
    }

    [Fact]
    public void PlaceBet_Rejects_Wrong_Actor()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // seats[0] is first actor

        var act = () => round.PlaceBet(seats[1], BetAction.Fold, 0m);

        act.Should().Throw<InvalidOperationException>().WithMessage("*твой ред*");
    }

    [Fact]
    public void PlaceBet_Call_Adds_Correct_Amount_To_Pot()
    {
        // Setup: seats[0] places a blind of 20m so the call level rises
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0] first in blind
        round.CollectAntes(seats, 10m);  // each ChipsWagered=10
        round.DealCards(seats);
        round.PlaceBlindBet(seats[0], 20m); // seats[0] ChipsWagered=30
        round.EndBlindBetting(round.CurrentActorId!.Value);            // seats[1] declined → seats[1] first in normal (not seats[0])

        round.PlaceBet(seats[1], BetAction.Call, 0m); // callAmount=30-10=20
        round.PlaceBet(seats[0], BetAction.Call, 0m); // callAmount=0 (already at level)

        round.Pot.Total.Should().Be(60m); // 10+10+20+20
        seats[1].Chips.Should().Be(470m); // 500-10-20
    }

    [Fact]
    public void PlaceBet_Raise_Updates_Bet_Level_And_Resets_Active_Players()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // _currentBetLevel=10, seats[0] first

        round.PlaceBet(seats[0], BetAction.Raise, 40m); // new total=50, _currentBetLevel=50

        // seats[1] must now call 50-10=40
        round.PlaceBet(seats[1], BetAction.Call, 0m); // calls 40

        round.Pot.Total.Should().Be(100m); // 10+10+40+40
    }

    [Fact]
    public void PlaceBet_Raise_Rejects_Amount_Not_Exceeding_Current_Level()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // _currentBetLevel=10

        // callAmount=0, newLevel=10+1=11 > 10 → should succeed
        // but a raise that puts total at exactly _currentBetLevel should fail
        var act = () => round.PlaceBet(seats[0], BetAction.Raise, 0m); // 0 is not positive

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Showdown_With_Single_Active_Seat_Completes_Round()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[0], BetAction.Fold, 0m); // seats[0] first, folds

        var result = round.Showdown([seats[1]], Rules);

        result.IsSvarka.Should().BeFalse();
        round.Phase.Should().Be(RoundPhase.Complete);
    }

    [Fact]
    public void Showdown_Svarka_Sets_Phase_To_Svarka()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);

        var result = round.Showdown(seats.Where(s => s.IsActive).ToList(), Rules);

        round.Phase.Should().BeOneOf(RoundPhase.Complete, RoundPhase.Svarka);
        result.Winners.Should().NotBeEmpty();
    }

    [Fact]
    public void AwardPot_Gives_Total_To_Winner()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[0], BetAction.Fold, 0m); // seats[0] folds

        var result      = round.Showdown([seats[1]], Rules);
        var winner      = seats.First(s => s.PlayerId == result.Winners[0]);
        var chipsBefore = winner.Chips;

        round.AwardPot([winner]);

        winner.Chips.Should().Be(chipsBefore + 20m); // pot = 2 × 10 ante
    }

    // ── light-bet helpers ────────────────────────────────────────────────────
    // Valid light-bet scenario: seats[0] has 30m (20m after ante), seats[1] raises 21m.
    // callAmount for seats[0] = 21m > Chips = 20m → seats[0] cannot afford to call.
    // dealer=0 → turn order=[seats[1], seats[0]], so seats[1] acts first and can raise.
    private (Round round, List<Seat> seats) SetUpForLightBet()
    {
        var seats = new List<Seat>
        {
            NewSeat(position: 0, chips: 30m),
            NewSeat(position: 1, chips: 500m)
        };
        var round = NewRound(seats, dealer: 0);
        round.CollectAntes(seats, 10m);                           // seats[0]=20m, seats[1]=490m
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);                                   // NormalBet; first actor=seats[1]
        round.PlaceBet(seats[1], BetAction.Raise, 21m);           // level=31; callAmt seats[0]=21
        return (round, seats);                                     // seats[0]: Chips=20 < callAmt=21
    }

    // ── light-bet tests ───────────────────────────────────────────────────────

    [Fact]
    public void DeclareLightBet_Transitions_Phase_To_LightBet()
    {
        var (round, seats) = SetUpForLightBet();

        round.DeclareLightBet(seats[0]);

        round.Phase.Should().Be(RoundPhase.LightBet);
    }

    [Fact]
    public void DeclareLightBet_Adds_All_Chips_To_Pot_And_Zeroes_Seat()
    {
        var (round, seats) = SetUpForLightBet();
        // Pot before light: 10+10+21 = 41m; seats[0].Chips = 20m

        round.DeclareLightBet(seats[0]);

        seats[0].Chips.Should().Be(0m);
        seats[0].Status.Should().Be(SeatStatus.Light);
        round.Pot.Total.Should().Be(61m); // 41 existing + 20m all-in
    }

    [Fact]
    public void DeclareLightBet_Throws_When_Not_In_NormalBet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats); // BlindBet phase

        var act = () => round.DeclareLightBet(seats[0]);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DeclareLightBet_Throws_When_Player_Can_Afford_Call()
    {
        // No raise — callAmount=0; any player with chips can call, so light is not allowed.
        var seats = TwoSeats();
        var round = NewRound(seats);   // seats[0] acts first (dealer=1)
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);        // seats[0] current actor; callAmount=0, Chips=490

        var act = () => round.DeclareLightBet(seats[0]);

        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*покриване*");
    }

    [Fact]
    public void DeclareLightBet_Throws_When_Player_Has_Enough_To_Cover_Raise()
    {
        // seats[1] raises 100; seats[0] has 490m > callAmount 100 → cannot go light.
        var seats = TwoSeats();
        var round = NewRound(seats, dealer: 0);   // seats[1] acts first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[1], BetAction.Raise, 100m);  // level=110; callAmt seats[0]=100

        var act = () => round.DeclareLightBet(seats[0]);   // seats[0].Chips=490 >= 100

        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*490*100*");
    }

    [Fact]
    public void PlaceBet_Works_In_LightBet_Phase()
    {
        // 3-player game: seats[1] raises above seats[0]'s chips.
        // dealer=2 → turnOrder=[seats[0], seats[1], seats[2]]; seats[0] acts first.
        // After seats[1] raises, clockwise order continues: seats[2] goes next, then seats[0].
        // seats[2] calls first; then seats[0] (Chips=20 < callAmt=25) declares Светло.
        var seats = new List<Seat>
        {
            NewSeat(position: 0, chips: 30m),
            NewSeat(position: 1, chips: 500m),
            NewSeat(position: 2, chips: 500m)
        };
        var round = NewRound(seats, dealer: 2);
        round.CollectAntes(seats, 10m);    // seats[0]=20m left; seats[1]/[2]=490m
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);            // first actor=seats[0]

        round.PlaceBet(seats[0], BetAction.Call, 0m);     // seats[0] checks (callAmt=0)
        round.PlaceBet(seats[1], BetAction.Raise, 25m);   // level=35; next actor=seats[2] (clockwise)
        round.PlaceBet(seats[2], BetAction.Call, 0m);     // seats[2] calls 25; next actor=seats[0]
        // seats[0] current actor: Chips=20 < callAmt=25 → light valid
        round.DeclareLightBet(seats[0]);                  // all-in 20m

        round.Pot.Total.Should().Be(100m);  // 3×10 ante + 25 raise + 25 call + 20 light
        seats[2].Chips.Should().Be(465m);   // 500 - 10 ante - 25 call
    }

    [Fact]
    public void Showdown_Works_From_LightBet_Phase_And_Includes_Light_Seat()
    {
        var (round, seats) = SetUpForLightBet();
        round.DeclareLightBet(seats[0]); // → LightBet

        var activeSeats = seats.Where(s => s.IsActive).ToList();
        var result      = round.Showdown(activeSeats, Rules);

        round.Phase.Should().BeOneOf(RoundPhase.Complete, RoundPhase.Svarka);
        result.Winners.Should().NotBeEmpty();
        activeSeats.Should().HaveCount(2); // both seats participate: Light + Active
    }

    [Fact]
    public void ResolveSvetloOutcome_MultipleBeaters_Resumes_From_Next_In_Rotation_Not_Seat_Zero()
    {
        // Regression test: 4 players, turnOrder=[p1, p2, p3, p4] (dealer=p4, bets last).
        // p1 and p2 check first (normal, unrelated to Светло). p3 then hits exactly 0
        // chips and is auto-declared Светло while it is genuinely their turn — so
        // _currentActorIndex sits at p3 (index 2), NOT at seat 0, when it happens.
        // p2 and p4 beat p3; p1 does not beat and is force-folded. Normal betting must
        // resume with p4 — the next player in rotation after p3 — not jump back to p2
        // just because p2 is first among the beaters in raw turn-order position.
        var p1 = NewSeat(position: 0, chips: 500m);
        var p2 = NewSeat(position: 1, chips: 500m);
        var p3 = NewSeat(position: 2, chips: 10m);  // exactly the ante → 0 chips after CollectAntes
        var p4 = NewSeat(position: 3, chips: 500m); // dealer
        var seats = new List<Seat> { p1, p2, p3, p4 };

        var round = Round.Begin(dealerPosition: 3, seats, Rules, _showdown); // turnOrder=[p1, p2, p3, p4]
        round.CollectAntes(seats, 10m); // p3.Chips → 0
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // straight to NormalBet; first actor=p1

        round.PlaceBet(p1, BetAction.Call, 0m); // p1 checks → next actor=p2
        round.PlaceBet(p2, BetAction.Call, 0m); // p2 checks → next actor=p3
        round.CurrentActorId.Should().Be(p3.PlayerId); // sanity: rotation genuinely reached p3

        // Override the random deal with deterministic hands to control the Svetlo evaluation.
        p3.ReceiveHand([Card.Of(Suit.Spades, Rank.Seven), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Clubs, Rank.Nine)]);   // best=9
        p1.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Clubs, Rank.Eight), Card.Of(Suit.Hearts, Rank.Eight)]);  // best=8 → loses
        p2.ReceiveHand([Card.Of(Suit.Spades, Rank.King), Card.Of(Suit.Diamonds, Rank.King), Card.Of(Suit.Hearts, Rank.King)]);    // Three Kings=30 → beats
        p4.ReceiveHand([Card.Of(Suit.Spades, Rank.Ace), Card.Of(Suit.Diamonds, Rank.Ace), Card.Of(Suit.Clubs, Rank.Ten)]);        // Two Aces=22 → beats

        var autoSvetloIds = round.TryAutoSvetlo();
        autoSvetloIds.Should().BeEquivalentTo([p3.PlayerId]);

        var outcome = round.ResolveSvetloOutcome(p3.PlayerId, Rules);

        outcome.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        outcome.ContinuingPlayerIds.Should().BeEquivalentTo([p2.PlayerId, p4.PlayerId]);
        p1.Status.Should().Be(SeatStatus.Folded);
        round.Phase.Should().Be(RoundPhase.NormalBet);
        round.CurrentActorId.Should().Be(p4.PlayerId); // next after p3, not p2 (first beater in raw order)
    }

    [Fact]
    public void TryAutoSvetlo_Declares_Every_ZeroChip_Seat_Simultaneously()
    {
        // Regression test: when two players both hit exactly 0 chips in the same ante pass,
        // both must go Light together — not just the first one found (FirstOrDefault bug).
        var p1 = NewSeat(position: 0, chips: 10m); // → 0 after ante
        var p2 = NewSeat(position: 1, chips: 10m); // → 0 after ante
        var p3 = NewSeat(position: 2, chips: 500m);
        var seats = new List<Seat> { p1, p2, p3 };

        var round = Round.Begin(dealerPosition: 2, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m); // p1, p2 → 0 chips
        round.DealCards(seats);
        round.SkipBlindPhaseIfAnyZeroChip(); // straight to NormalBet

        var autoSvetloIds = round.TryAutoSvetlo();

        autoSvetloIds.Should().BeEquivalentTo([p1.PlayerId, p2.PlayerId]);
        p1.Status.Should().Be(SeatStatus.Light);
        p2.Status.Should().Be(SeatStatus.Light);
        p3.Status.Should().Be(SeatStatus.Active);
        round.Phase.Should().Be(RoundPhase.LightBet);
    }

    [Fact]
    public void ResolveSvetloOutcome_MultipleLightSeats_StrongerWinsOutright_WeakerLightAlsoForceFolded()
    {
        // Two simultaneous Light seats are treated like ordinary contenders against each
        // other: the stronger Light hand becomes the bar, and the weaker Light hand is
        // eliminated exactly like any other seat that can't beat it.
        var p1 = NewSeat(position: 0, chips: 10m);  // Light, weaker hand (9)
        var p2 = NewSeat(position: 1, chips: 10m);  // Light, stronger hand (Three Kings=30)
        var p3 = NewSeat(position: 2, chips: 500m); // Active, can't beat 30 either
        var seats = new List<Seat> { p1, p2, p3 };

        var round = Round.Begin(dealerPosition: 2, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.SkipBlindPhaseIfAnyZeroChip();

        p1.ReceiveHand([Card.Of(Suit.Spades, Rank.Seven), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Clubs, Rank.Nine)]);
        p2.ReceiveHand([Card.Of(Suit.Spades, Rank.King), Card.Of(Suit.Diamonds, Rank.King), Card.Of(Suit.Hearts, Rank.King)]);
        p3.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Clubs, Rank.Eight), Card.Of(Suit.Hearts, Rank.Nine)]);

        var autoSvetloIds = round.TryAutoSvetlo();
        autoSvetloIds.Should().BeEquivalentTo([p1.PlayerId, p2.PlayerId]);

        var outcome = round.ResolveSvetloOutcome(autoSvetloIds[0], Rules);

        outcome.Type.Should().Be(SvetloOutcomeType.SvetloWins);
        outcome.SvetloPlayerId.Should().Be(p2.PlayerId);
        outcome.WinnerId.Should().Be(p2.PlayerId);
        p1.Status.Should().Be(SeatStatus.Folded); // weaker Light seat, eliminated like any loser
        p3.Status.Should().Be(SeatStatus.Folded);
        round.Phase.Should().Be(RoundPhase.Complete);
    }

    [Fact]
    public void ResolveSvetloOutcome_TwoLightSeats_Tied_GoesToSvarka()
    {
        // Both Light seats score exactly 22 (Two Aces, any suit) — a tie between them
        // sends both into a Svetlo-mode Svarka, same as a tie against a regular challenger.
        var p1 = NewSeat(position: 0, chips: 10m);
        var p2 = NewSeat(position: 1, chips: 10m);
        var p3 = NewSeat(position: 2, chips: 500m);
        var seats = new List<Seat> { p1, p2, p3 };

        var round = Round.Begin(dealerPosition: 2, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.SkipBlindPhaseIfAnyZeroChip();

        p1.ReceiveHand([Card.Of(Suit.Spades, Rank.Ace), Card.Of(Suit.Diamonds, Rank.Ace), Card.Of(Suit.Clubs, Rank.Nine)]);
        p2.ReceiveHand([Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Clubs, Rank.Ace), Card.Of(Suit.Diamonds, Rank.Eight)]);
        p3.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Clubs, Rank.Eight), Card.Of(Suit.Hearts, Rank.Nine)]);

        var autoSvetloIds = round.TryAutoSvetlo();
        var outcome = round.ResolveSvetloOutcome(autoSvetloIds[0], Rules);

        outcome.Type.Should().Be(SvetloOutcomeType.Svarka);
        outcome.SvarkaPlayerIds.Should().BeEquivalentTo([p1.PlayerId, p2.PlayerId]);
        p3.Status.Should().Be(SeatStatus.Folded);
        round.Phase.Should().Be(RoundPhase.Svarka);
    }

    [Fact]
    public void CurrentActorId_Returns_First_Left_Of_Dealer_In_BlindBet()
    {
        // dealer=1, seats sorted by position: [pos:0, pos:1], dealerIdx=1
        // turnOrder = [seats[0], seats[1]]
        var seats = TwoSeats();
        var round = NewRound(seats, dealer: 1);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.CurrentActorId.Should().Be(seats[0].PlayerId);
    }

    [Fact]
    public void CurrentActorId_Advances_After_Blind_Bet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats, dealer: 1); // seats[0] first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.PlaceBlindBet(seats[0], 20m);

        round.CurrentActorId.Should().Be(seats[1].PlayerId);
    }

    [Fact]
    public void CurrentActorId_Is_Null_Outside_Betting_Phases()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);

        round.CurrentActorId.Should().BeNull(); // Ante phase
    }

    [Fact]
    public void BeginSvarka_Starts_At_Dealing_With_Carried_Pot()
    {
        var seats        = TwoSeats();
        var carryoverPot = Pot.Empty().Add(PlayerId.New(), 300m);
        var round        = NewSvarkaRound(seats, dealer: 1, pot: carryoverPot);

        round.Phase.Should().Be(RoundPhase.Dealing);
        round.Pot.Total.Should().Be(300m);
        round.DealerPosition.Should().Be(1);
    }

    [Fact]
    public void BeginSvarka_Has_Fresh_Deck_And_Skips_Ante()
    {
        var seats = TwoSeats();
        var round = NewSvarkaRound(seats, pot: Pot.Empty().Add(PlayerId.New(), 100m));

        // DealCards succeeds from Dealing phase — no CollectAntes needed
        round.DealCards(seats);

        round.Phase.Should().Be(RoundPhase.BlindBet);
        seats.Should().AllSatisfy(s => s.Hand.Should().HaveCount(3));
    }

    [Fact]
    public void BeginSvarka_Cannot_Collect_Antes()
    {
        var seats = TwoSeats();
        var round = NewSvarkaRound(seats, pot: Pot.Empty().Add(PlayerId.New(), 100m));

        var act = () => round.CollectAntes(seats, 10m);

        act.Should().Throw<InvalidOperationException>();
    }

    // ── AutoWinnerId ──────────────────────────────────────────────────────────

    [Fact]
    public void AutoWinnerId_Returns_Null_During_BlindBet_Phase()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats); // now in BlindBet

        round.AutoWinnerId.Should().BeNull();
    }

    [Fact]
    public void AutoWinnerId_Returns_Null_When_Multiple_Players_Active_In_NormalBet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // NormalBet, both seats Active

        round.AutoWinnerId.Should().BeNull();
    }

    [Fact]
    public void AutoWinnerId_Returns_Remaining_Player_When_All_Others_Fold()
    {
        // dealer=0 → seats[1] acts first; seats[1] raises so seats[0] faces callAmount > 0
        var seats = TwoSeats();
        var round = NewRound(seats, dealer: 0);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[1], BetAction.Raise, 20m);
        round.PlaceBet(seats[0], BetAction.Fold, 0m); // actual fold, 1 active remains

        round.AutoWinnerId.Should().Be(seats[1].PlayerId);
    }

    // ── IsBettingComplete ─────────────────────────────────────────────────────

    [Fact]
    public void IsBettingComplete_False_During_BlindBet()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);

        round.IsBettingComplete.Should().BeFalse();
    }

    [Fact]
    public void IsBettingComplete_False_When_Active_Players_Remain()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // both seats still in _activePlayers

        round.IsBettingComplete.Should().BeFalse();
    }

    [Fact]
    public void IsBettingComplete_True_When_All_Players_Have_Acted()
    {
        // Both players call/check → _activePlayers drains; 2 active seats so AutoWinnerId=null
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0] first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats[0], BetAction.Call, 0m); // check — callAmount=0
        round.PlaceBet(seats[1], BetAction.Call, 0m);

        round.IsBettingComplete.Should().BeTrue();
    }

    // ── 3-player raise order ─────────────────────────────────────────────────

    [Fact]
    public void PlaceBet_Raise_Next_Actor_Is_Clockwise_After_Raiser()
    {
        // dealer=2 → turnOrder=[seats[0], seats[1], seats[2]]; seats[0] acts first.
        // seats[1] raises → clockwise next is seats[2] (NOT seats[0]).
        var seats = new List<Seat>
        {
            NewSeat(position: 0),
            NewSeat(position: 1),
            NewSeat(position: 2)
        };
        var round = NewRound(seats, dealer: 2);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // seats[0] is first actor

        round.PlaceBet(seats[0], BetAction.Call, 0m);    // seats[0] checks
        round.PlaceBet(seats[1], BetAction.Raise, 50m);  // seats[1] raises

        // After the raise the next actor must be seats[2], not seats[0].
        round.CurrentActorId.Should().Be(seats[2].PlayerId);
    }

    [Fact]
    public void PlaceBet_Raise_Raiser_Excluded_From_Active_Players()
    {
        // After a raise the raiser must NOT appear again in the active set.
        // Verify by having the only remaining responder call — IsBettingComplete should be true.
        var seats = TwoSeats();
        var round = NewRound(seats); // dealer=1 → seats[0] acts first
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);

        round.PlaceBet(seats[0], BetAction.Raise, 30m); // seats[0] raises
        round.PlaceBet(seats[1], BetAction.Call, 0m);   // seats[1] calls — only responder

        // If seats[0] were still in _activePlayers, IsBettingComplete would be false.
        round.IsBettingComplete.Should().BeTrue();
    }

    [Fact]
    public void PlaceBet_Raise_Then_Reraise_Correct_Order_In_3Players()
    {
        // dealer=2 → turnOrder=[seats[0], seats[1], seats[2]].
        // seats[1] raises; seats[2] re-raises; next actor must be seats[0] (clockwise from seats[2]).
        var seats = new List<Seat>
        {
            NewSeat(position: 0),
            NewSeat(position: 1),
            NewSeat(position: 2)
        };
        var round = NewRound(seats, dealer: 2);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // seats[0] first

        round.PlaceBet(seats[0], BetAction.Call, 0m);    // check
        round.PlaceBet(seats[1], BetAction.Raise, 20m);  // raise to 30 total
        round.PlaceBet(seats[2], BetAction.Raise, 30m);  // re-raise to 60 total; next = seats[0]

        round.CurrentActorId.Should().Be(seats[0].PlayerId);
    }

    // ── New scenario 1: legit covering Call/Raise must not force Svetlo ────────

    [Fact]
    public void TryAutoSvetlo_Does_Not_Fire_For_Own_Legit_Covering_Call_But_Fires_Once_ReRaised()
    {
        // 3 players, dealer=2 → turnOrder=[seats[0], seats[1], seats[2]].
        // seats[2] has exactly enough (20m) to legitimately call a 10m raise down to 0 chips —
        // that is a normal all-in call on their own turn, NOT a forced Svetlo declaration.
        var seats = new List<Seat>
        {
            NewSeat(position: 0, chips: 500m),
            NewSeat(position: 1, chips: 500m),
            NewSeat(position: 2, chips: 20m), // → 10m after ante
        };
        var round = NewRound(seats, dealer: 2);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // NormalBet; seats[0] first

        round.PlaceBet(seats[0], BetAction.Call, 0m);   // check
        round.PlaceBet(seats[1], BetAction.Raise, 10m); // level=20; callAmount seats[2]=10=Chips exactly
        round.PlaceBet(seats[2], BetAction.Call, 0m);   // legit full covering call → Chips=0

        // The 0-chip call was a legitimate, voluntary action — must NOT auto-declare Svetlo.
        round.TryAutoSvetlo().Should().BeEmpty();
        seats[2].Status.Should().Be(SeatStatus.Active);
        round.Phase.Should().Be(RoundPhase.NormalBet);
        round.IsBettingComplete.Should().BeFalse(); // seats[0] still owes a response to the raise

        // Now someone re-raises past seats[2] — THIS time seats[2] genuinely cannot respond.
        round.PlaceBet(seats[0], BetAction.Raise, 50m);

        var autoSvetloIds = round.TryAutoSvetlo();
        autoSvetloIds.Should().BeEquivalentTo([seats[2].PlayerId]);
        seats[2].Status.Should().Be(SeatStatus.Light);
        round.Phase.Should().Be(RoundPhase.LightBet);
    }

    // ── A6: mid-blind 0-chip event refunds the whole blind sub-round ───────────

    [Fact]
    public void TryAutoSvetloFromBlind_Refunds_Every_Blind_Bet_And_Forces_Light_On_Trigger_Seat()
    {
        // 3 players, dealer=2 → turnOrder=[seats[0], seats[1], seats[2]]; seats[0] first.
        // seats[1] blind-bets down to exactly 0 — this must void the WHOLE blind sub-round:
        // seats[0]'s earlier blind bet is refunded too, not just seats[1]'s own.
        var seats = new List<Seat>
        {
            NewSeat(position: 0, chips: 500m),
            NewSeat(position: 1, chips: 30m), // → 20m after ante
            NewSeat(position: 2, chips: 500m),
        };
        var round = NewRound(seats, dealer: 2);
        round.CollectAntes(seats, 10m); // seats[1]=20m
        round.DealCards(seats);

        round.PlaceBlindBet(seats[0], 10m); // seats[0]: 500-10ante-10blind=480
        round.PlaceBlindBet(seats[1], 20m); // doubling rule: >= 2×10=20; consumes all 20m → 0 chips

        var potBeforeTrigger = round.Pot.Total; // 30 (3×10 ante) + 10 (seats[0] blind) + 20 (seats[1] blind) = 60

        var triggeredIds = round.TryAutoSvetloFromBlind();

        triggeredIds.Should().BeEquivalentTo([seats[1].PlayerId]);
        round.Phase.Should().Be(RoundPhase.LightBet);
        seats[1].Status.Should().Be(SeatStatus.Light);

        // Every blind bet placed this hand is refunded — including the trigger seat's own.
        seats[0].Chips.Should().Be(490m);        // 500 - 10 ante, blind refunded
        seats[0].IsBlind.Should().BeFalse();
        seats[1].Chips.Should().Be(20m);         // 30 - 10 ante, blind refunded — NOT 0 anymore
        seats[1].IsBlind.Should().BeFalse();
        round.Pot.Total.Should().Be(potBeforeTrigger - 10m - 20m); // only the 3×10 ante remains
        round.Pot.Total.Should().Be(30m);
    }

    [Fact]
    public void TryAutoSvetloFromBlind_Is_NoOp_Outside_BlindBet_Phase()
    {
        var seats = TwoSeats();
        var round = NewRound(seats);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // NormalBet

        round.TryAutoSvetloFromBlind().Should().BeEmpty();
        round.Phase.Should().Be(RoundPhase.NormalBet);
    }

    // ── A7: 0-chip dealer wins if nobody beats them ─────────────────────────────

    [Fact]
    public void ResolveSvetloOutcome_ZeroChip_Dealer_Wins_When_Nobody_Beats_Them()
    {
        // dealer=1 (seats[1]), exactly the ante → 0 chips after CollectAntes.
        var dealer = NewSeat(position: 1, chips: 10m);
        var other  = NewSeat(position: 0, chips: 500m);
        var seats  = new List<Seat> { other, dealer };

        var round = Round.Begin(dealerPosition: 1, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m); // dealer → 0 chips
        round.DealCards(seats);
        round.SkipBlindPhaseIfAnyZeroChip(); // A2 path — straight to NormalBet

        dealer.ReceiveHand([Card.Of(Suit.Spades, Rank.King), Card.Of(Suit.Diamonds, Rank.Queen), Card.Of(Suit.Clubs, Rank.Jack)]); // best=10
        other.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Hearts, Rank.Eight), Card.Of(Suit.Spades, Rank.Nine)]); // best=9 → loses

        var autoSvetloIds = round.TryAutoSvetlo();
        autoSvetloIds.Should().BeEquivalentTo([dealer.PlayerId]);

        var outcome = round.ResolveSvetloOutcome(dealer.PlayerId, Rules);

        outcome.Type.Should().Be(SvetloOutcomeType.SvetloWins);
        outcome.WinnerId.Should().Be(dealer.PlayerId);
        round.Phase.Should().Be(RoundPhase.Complete);

        var potBeforeAward = round.Pot.Total;
        round.AwardPot([dealer]);
        dealer.Chips.Should().Be(potBeforeAward);
    }

    // ── E3: no separate "unlimited" mode once Svetlo continues normal betting ──

    [Fact]
    public void PlaceBet_Raise_After_NormalContinue_Is_Still_Capped_By_Own_Stack()
    {
        // 3 players, dealer=2 → turnOrder=[p1, p2, p3]. p2 auto-Svetlos on 0 chips;
        // p1 and p3 both beat p2's reference score → NormalContinue between them.
        var p1 = NewSeat(position: 0, chips: 500m);
        var p2 = NewSeat(position: 1, chips: 10m);  // → 0 after ante
        var p3 = NewSeat(position: 2, chips: 40m);  // → 30m after ante
        var seats = new List<Seat> { p1, p2, p3 };

        var round = Round.Begin(dealerPosition: 2, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.SkipBlindPhaseIfAnyZeroChip();

        p2.ReceiveHand([Card.Of(Suit.Spades, Rank.Seven), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Clubs, Rank.Nine)]);  // best=9
        p1.ReceiveHand([Card.Of(Suit.Diamonds, Rank.King), Card.Of(Suit.Hearts, Rank.Queen), Card.Of(Suit.Spades, Rank.Jack)]);  // best=10 → beats
        p3.ReceiveHand([Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Spades, Rank.Eight), Card.Of(Suit.Diamonds, Rank.Nine)]);   // best=11 → beats

        var autoSvetloIds = round.TryAutoSvetlo();
        var outcome = round.ResolveSvetloOutcome(autoSvetloIds[0], Rules);
        outcome.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        round.Phase.Should().Be(RoundPhase.NormalBet);

        // p3 has only 30m left — trying to raise beyond their own stack must still throw,
        // exactly like ordinary Raise outside of any Svetlo path. No "no limit" mode exists.
        var actorId = round.CurrentActorId!.Value;
        var actor   = new List<Seat> { p1, p3 }.First(s => s.PlayerId == actorId);
        var tooMuch = actor.Chips + 1m;
        var act     = () => round.PlaceBet(actor, BetAction.Raise, tooMuch);

        act.Should().Throw<InvalidOperationException>();
    }


    // ── B8/B9: chained auto-Svetlo inside a Svetlo continuation ─────────────────

    [Fact]
    public void ChainedAutoSvetlo_Depth2_Second_ZeroChip_Beater_Mid_Continuation()
    {
        // 5 players, dealer=4 (p5) → turnOrder=[p1..p5], p1 first.
        // Cycle 1: p2 auto-Svetlos on 0 chips (ante-exact). p1 loses (force-folded);
        // p3, p4, p5 all beat p2 → NormalContinue among {p3, p4, p5}.
        // Cycle 2 (mid-continuation): p4 legitimately calls all-in to exactly 0 (not flagged —
        // New-scenario-1 fix), then is re-raised past → NOW p4 genuinely cannot respond →
        // second auto-Svetlo fires (chain depth 2, the "BUG-6" path).
        var p1 = NewSeat(position: 0, chips: 500m);
        var p2 = NewSeat(position: 1, chips: 10m);  // → 0 after ante (cycle-1 trigger)
        var p3 = NewSeat(position: 2, chips: 500m); // designated raiser (huge stack)
        var p4 = NewSeat(position: 3, chips: 20m);  // → 10m after ante (cycle-2 trigger)
        var p5 = NewSeat(position: 4, chips: 500m); // dealer
        var seats = new List<Seat> { p1, p2, p3, p4, p5 };

        var round = Round.Begin(dealerPosition: 4, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value); // straight to NormalBet

        p1.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Clubs, Rank.Eight), Card.Of(Suit.Hearts, Rank.Eight)]); // best=8 → loses c1
        p2.ReceiveHand([Card.Of(Suit.Spades, Rank.Seven), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Clubs, Rank.Nine)]);  // best=9 (c1 reference)
        p3.ReceiveHand([Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Spades, Rank.Eight), Card.Of(Suit.Diamonds, Rank.Nine)]);   // best=11 → beats c1 & c2
        p4.ReceiveHand([Card.Of(Suit.Diamonds, Rank.King), Card.Of(Suit.Hearts, Rank.Eight), Card.Of(Suit.Spades, Rank.Nine)]);  // best=10 (c2 reference)
        p5.ReceiveHand([Card.Of(Suit.Clubs, Rank.Ace), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Hearts, Rank.Nine)]);    // best=11 → beats c1 & c2

        // ── Cycle 1 ──
        var cycle1Ids = round.TryAutoSvetlo();
        cycle1Ids.Should().BeEquivalentTo([p2.PlayerId]);

        var outcome1 = round.ResolveSvetloOutcome(p2.PlayerId, Rules);
        outcome1.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        outcome1.ContinuingPlayerIds.Should().BeEquivalentTo([p3.PlayerId, p4.PlayerId, p5.PlayerId]);
        p1.Status.Should().Be(SeatStatus.Folded);
        round.Phase.Should().Be(RoundPhase.NormalBet);

        // ── Cycle 2 setup: drive p4 to a legit covering all-in (p3 does the deliberate raise) ──
        DriveToExactCoveringCall(round, raiser: p3, target: p4, passthrough: p5);
        p4.Chips.Should().Be(0m);
        round.TryAutoSvetlo().Should().BeEmpty(); // own legit call — not flagged yet
        p4.Status.Should().Be(SeatStatus.Active);

        // p5 re-raises past p4 → p4 is back on the hook and genuinely can't respond.
        round.PlaceBet(p5, BetAction.Raise, 50m);

        var cycle2Ids = round.TryAutoSvetlo();
        cycle2Ids.Should().BeEquivalentTo([p4.PlayerId]); // chain depth 2

        var outcome2 = round.ResolveSvetloOutcome(p4.PlayerId, Rules);

        // p3 (11) and p5 (11) both beat p4's reference score (10) → normal betting resumes
        // between them — proves the chain resolves cleanly into a further valid outcome.
        outcome2.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        outcome2.ContinuingPlayerIds.Should().BeEquivalentTo([p3.PlayerId, p5.PlayerId]);
        round.Phase.Should().Be(RoundPhase.NormalBet);
    }

    [Fact]
    public void ChainedAutoSvetlo_Depth3_Third_ZeroChip_Beater_During_Second_Continuation()
    {
        // 7 players, dealer=6 (p7) → turnOrder=[p1..p7], p1 first.
        // Cycle 1: p2 auto-Svetlos (0 chips) → p3, p4, p5, p6, p7 all beat → NormalContinue.
        // Cycle 2: p4 legitimately calls all-in to 0 during the continuation, then is
        // re-raised past → second auto-Svetlo (depth 2) → p3, p5, p6, p7 all beat p4's
        // reference score → NormalContinue again.
        // Cycle 3: p6 legitimately calls all-in to 0, then is re-raised past → THIRD
        // auto-Svetlo (depth 3, B9) → resolves cleanly with no exception.
        var p1 = NewSeat(position: 0, chips: 500m);
        var p2 = NewSeat(position: 1, chips: 10m);  // → 0 after ante (cycle-1 trigger)
        var p3 = NewSeat(position: 2, chips: 500m); // designated raiser throughout (huge stack)
        var p4 = NewSeat(position: 3, chips: 20m);  // → 10m after ante (cycle-2 trigger)
        var p5 = NewSeat(position: 4, chips: 500m);
        var p6 = NewSeat(position: 5, chips: 30m);  // → 20m after ante (cycle-3 trigger)
        var p7 = NewSeat(position: 6, chips: 500m); // dealer
        var seats = new List<Seat> { p1, p2, p3, p4, p5, p6, p7 };

        var round = Round.Begin(dealerPosition: 6, seats, Rules, _showdown);
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);

        p1.ReceiveHand([Card.Of(Suit.Diamonds, Rank.Seven), Card.Of(Suit.Clubs, Rank.Eight), Card.Of(Suit.Hearts, Rank.Eight)]); // best=8 → loses c1
        p2.ReceiveHand([Card.Of(Suit.Spades, Rank.Seven), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Clubs, Rank.Nine)]);  // best=9 (c1 reference)
        p3.ReceiveHand([Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Spades, Rank.Eight), Card.Of(Suit.Diamonds, Rank.Nine)]);   // best=11 → beats c1 & c2, loses c3
        p4.ReceiveHand([Card.Of(Suit.Diamonds, Rank.King), Card.Of(Suit.Hearts, Rank.Eight), Card.Of(Suit.Spades, Rank.Nine)]);  // best=10 (c2 reference)
        p5.ReceiveHand([Card.Of(Suit.Clubs, Rank.Ace), Card.Of(Suit.Diamonds, Rank.Eight), Card.Of(Suit.Hearts, Rank.Nine)]);    // best=11 → beats c1 & c2, loses c3
        p6.ReceiveHand([Card.Of(Suit.Spades, Rank.Ace), Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Diamonds, Rank.King)]);     // Two Aces=22 (c3 reference)
        p7.ReceiveHand([Card.Of(Suit.Hearts, Rank.King), Card.Of(Suit.Spades, Rank.Nine), Card.Of(Suit.Diamonds, Rank.Ace)]);    // best=11 → beats c1 & c2, loses c3

        // ── Cycle 1 ──
        var cycle1Ids = round.TryAutoSvetlo();
        cycle1Ids.Should().BeEquivalentTo([p2.PlayerId]);
        var outcome1 = round.ResolveSvetloOutcome(p2.PlayerId, Rules);
        outcome1.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        outcome1.ContinuingPlayerIds.Should()
            .BeEquivalentTo([p3.PlayerId, p4.PlayerId, p5.PlayerId, p6.PlayerId, p7.PlayerId]);

        // ── Cycle 2: drive p4 to a legit all-in, then re-raise past them ──
        DriveToExactCoveringCall(round, raiser: p3, target: p4, passthrough: [p5, p6, p7]);
        p4.Chips.Should().Be(0m);
        round.TryAutoSvetlo().Should().BeEmpty();

        // p3 already used its turn as raiser this cycle — whoever's next among the survivors
        // reopens action past p4.
        var reRaiser2 = SeatFor(round.CurrentActorId!.Value, p5, p6, p7);
        round.PlaceBet(reRaiser2, BetAction.Raise, 15m); // keeps the level low enough that p6 (20m left) can still pass through it in cycle 3

        var cycle2Ids = round.TryAutoSvetlo();
        cycle2Ids.Should().BeEquivalentTo([p4.PlayerId]); // chain depth 2

        var outcome2 = round.ResolveSvetloOutcome(p4.PlayerId, Rules);
        outcome2.Type.Should().Be(SvetloOutcomeType.NormalContinue);
        outcome2.ContinuingPlayerIds.Should().BeEquivalentTo([p3.PlayerId, p5.PlayerId, p6.PlayerId, p7.PlayerId]);
        round.Phase.Should().Be(RoundPhase.NormalBet);

        // ── Cycle 3: drive p6 to a legit all-in, then re-raise past them ──
        DriveToExactCoveringCall(round, raiser: p3, target: p6, passthrough: [p5, p7]);
        p6.Chips.Should().Be(0m);
        round.TryAutoSvetlo().Should().BeEmpty();

        var reRaiser3 = SeatFor(round.CurrentActorId!.Value, p5, p7);
        round.PlaceBet(reRaiser3, BetAction.Raise, 25m);

        var cycle3Ids = round.TryAutoSvetlo();
        cycle3Ids.Should().BeEquivalentTo([p6.PlayerId]); // chain depth 3 (B9)

        var outcome3 = round.ResolveSvetloOutcome(p6.PlayerId, Rules);

        // p3, p5, p7 (all 11) lose to p6's Two Aces (22) → Svetlo wins outright, no exception
        // anywhere in a 3-deep chain across a 7-player table.
        outcome3.Type.Should().Be(SvetloOutcomeType.SvetloWins);
        outcome3.WinnerId.Should().Be(p6.PlayerId);
        round.Phase.Should().Be(RoundPhase.Complete);
    }
}

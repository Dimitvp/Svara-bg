namespace Svara.Game.Tests.Domain;

/// <summary>
/// <see cref="Round.GetLegalActions"/> must agree with what the round actually accepts: in every
/// scenario, each action it marks legal succeeds and each one it marks illegal throws. Every action
/// is tried on a freshly built scenario, so one attempt never changes the state the next one sees.
/// </summary>
public sealed class RoundLegalActionsTests
{
    private const decimal Ante = 10m;
    private const decimal Step = 0.01m;

    private static readonly IShowdownService Showdown = new ShowdownService(new HandScorer());

    private sealed record Scenario(Round Round, Seat Actor, IReadOnlyList<Seat> Seats);

    // dealer = last seat → turn order starts at seats[0].
    private static (Round Round, List<Seat> Seats) DealtRound(params decimal[] stacks)
    {
        var seats = stacks.Select((chips, i) => new Seat(PlayerId.New(), i, chips)).ToList();
        var round = Round.Begin(dealerPosition: seats.Count - 1, seats, TableRules.Default, Showdown);
        round.CollectAntes(seats, Ante);
        round.DealCards(seats);
        return (round, seats);
    }

    private static Seat CurrentActor(Round round, IEnumerable<Seat> seats)
        => seats.First(s => s.PlayerId == round.CurrentActorId);

    private static Scenario FirstBlind()
    {
        var (round, seats) = DealtRound(500m, 500m);
        return new(round, seats[0], seats);
    }

    private static Scenario SecondBlindAfterAnteSizedBlind()
    {
        var (round, seats) = DealtRound(500m, 500m, 500m);
        round.PlaceBlindBet(seats[0], Ante);
        return new(round, seats[1], seats);
    }

    // Blinds 10, 20, 40: seats[1] must double the LAST blind (80). Doubling the biggest running
    // total (seats[0]: 10 + 40 = 50 → 100), as the HUD used to, asks for more than the rule.
    private static Scenario SecondCircleBlind()
    {
        var (round, seats) = DealtRound(500m, 500m);
        round.PlaceBlindBet(seats[0], Ante);
        round.PlaceBlindBet(seats[1], 2 * Ante);
        round.PlaceBlindBet(seats[0], 4 * Ante);
        return new(round, seats[1], seats);
    }

    // 5 chips left after the ante, the first blind must be 10.
    private static Scenario BlindTooShortToBlind()
    {
        var (round, seats) = DealtRound(15m, 500m);
        return new(round, seats[0], seats);
    }

    private static Scenario NormalBetNothingToCall()
    {
        var (round, seats) = DealtRound(500m, 500m);
        round.EndBlindBetting(seats[0].PlayerId);
        return new(round, seats[0], seats);
    }

    private static Scenario NormalBetFacingRaise()
    {
        var (round, seats) = DealtRound(500m, 500m);
        round.EndBlindBetting(seats[0].PlayerId);
        round.PlaceBet(seats[0], BetAction.Raise, 50m);
        return new(round, seats[1], seats);
    }

    // After an ante-sized blind by seats[0] and a decline by seats[1], seats[1] must call the blind.
    private static Scenario NormalBetFacingBlind()
    {
        var (round, seats) = DealtRound(500m, 500m);
        round.PlaceBlindBet(seats[0], Ante);
        round.EndBlindBetting(seats[1].PlayerId);
        return new(round, seats[1], seats);
    }

    // 20 chips left after the ante, facing a 50 raise: only fold or Светло.
    private static Scenario ShortStackFacingRaise()
    {
        var (round, seats) = DealtRound(500m, 30m);
        round.EndBlindBetting(seats[0].PlayerId);
        round.PlaceBet(seats[0], BetAction.Raise, 50m);
        return new(round, seats[1], seats);
    }

    // Exactly the call left: calling is legal, raising is not.
    private static Scenario StackEqualsCall()
    {
        var (round, seats) = DealtRound(500m, 60m);
        round.EndBlindBetting(seats[0].PlayerId);
        round.PlaceBet(seats[0], BetAction.Raise, 50m);
        return new(round, seats[1], seats);
    }

    // seats[1] declared Светло; seats[2] acts in LightBet — Светло can't be declared twice.
    private static Scenario LightBetNextActor()
    {
        var (round, seats) = DealtRound(500m, 30m, 500m);
        round.EndBlindBetting(seats[0].PlayerId);
        round.PlaceBet(seats[0], BetAction.Raise, 50m);
        round.DeclareLightBet(seats[1]);
        return new(round, CurrentActor(round, seats), seats);
    }

    private static Scenario NotTheActorsTurn()
    {
        var (round, seats) = DealtRound(500m, 500m);
        return new(round, seats[1], seats);
    }

    private static Scenario AfterShowdown()
    {
        var (round, seats) = DealtRound(500m, 500m);
        round.EndBlindBetting(seats[0].PlayerId);
        round.PlaceBet(seats[0], BetAction.Call, 0m);
        round.PlaceBet(seats[1], BetAction.Call, 0m);
        round.Showdown(seats, TableRules.Default);
        return new(round, seats[0], seats);
    }

    public static TheoryData<string> Scenarios() =>
    [
        nameof(FirstBlind), nameof(SecondBlindAfterAnteSizedBlind), nameof(SecondCircleBlind),
        nameof(BlindTooShortToBlind), nameof(NormalBetNothingToCall), nameof(NormalBetFacingRaise),
        nameof(NormalBetFacingBlind), nameof(ShortStackFacingRaise), nameof(StackEqualsCall),
        nameof(LightBetNextActor), nameof(NotTheActorsTurn), nameof(AfterShowdown),
    ];

    private static Scenario Build(string name) => name switch
    {
        nameof(FirstBlind)                     => FirstBlind(),
        nameof(SecondBlindAfterAnteSizedBlind) => SecondBlindAfterAnteSizedBlind(),
        nameof(SecondCircleBlind)              => SecondCircleBlind(),
        nameof(BlindTooShortToBlind)           => BlindTooShortToBlind(),
        nameof(NormalBetNothingToCall)         => NormalBetNothingToCall(),
        nameof(NormalBetFacingRaise)           => NormalBetFacingRaise(),
        nameof(NormalBetFacingBlind)           => NormalBetFacingBlind(),
        nameof(ShortStackFacingRaise)          => ShortStackFacingRaise(),
        nameof(StackEqualsCall)                => StackEqualsCall(),
        nameof(LightBetNextActor)              => LightBetNextActor(),
        nameof(NotTheActorsTurn)               => NotTheActorsTurn(),
        nameof(AfterShowdown)                  => AfterShowdown(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    private static LegalActions LegalFor(string scenario)
    {
        var s = Build(scenario);
        return s.Round.GetLegalActions(s.Actor.PlayerId);
    }

    // ── The contract: legal ⇔ accepted ────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Every_Action_Marked_Legal_Succeeds_And_Every_Other_Throws(string scenario)
    {
        var legal = LegalFor(scenario);
        // Amounts for actions the scenario offers no range for — any amount must be refused.
        var blind = legal.MinBlind > 0 ? legal.MinBlind : Ante;
        var raise = legal.MinRaise > 0 ? legal.MinRaise : Ante;

        AssertAccepted(scenario, legal.CanBlind,        (r, a) => r.PlaceBlindBet(a, blind));
        AssertAccepted(scenario, legal.CanBlind,        (r, a) => r.PlaceBlindBet(a, legal.MaxBlind));
        AssertAccepted(scenario, legal.CanEndBlind,     (r, a) => r.EndBlindBetting(a.PlayerId));
        AssertAccepted(scenario, legal.CanFold,         (r, a) => r.PlaceBet(a, BetAction.Fold, 0m));
        AssertAccepted(scenario, legal.CanCall,         (r, a) => r.PlaceBet(a, BetAction.Call, 0m));
        AssertAccepted(scenario, legal.CanRaise,        (r, a) => r.PlaceBet(a, BetAction.Raise, raise));
        AssertAccepted(scenario, legal.CanRaise,        (r, a) => r.PlaceBet(a, BetAction.Raise, legal.MaxRaise));
        AssertAccepted(scenario, legal.CanDeclareLight, (r, a) => r.DeclareLightBet(a));

        // Just outside the ranges is refused.
        if (legal.CanBlind)
        {
            AssertAccepted(scenario, false, (r, a) => r.PlaceBlindBet(a, legal.MinBlind - Step));
            AssertAccepted(scenario, false, (r, a) => r.PlaceBlindBet(a, legal.MaxBlind + Step));
        }
        if (legal.CanRaise)
        {
            AssertAccepted(scenario, false, (r, a) => r.PlaceBet(a, BetAction.Raise, legal.MinRaise - Step));
            AssertAccepted(scenario, false, (r, a) => r.PlaceBet(a, BetAction.Raise, legal.MaxRaise + Step));
        }
    }

    private static void AssertAccepted(string scenario, bool expected, Action<Round, Seat> action)
    {
        var s = Build(scenario);
        var act = () => action(s.Round, s.Actor);
        if (expected) act.Should().NotThrow();
        else          act.Should().Throw<Exception>();
    }

    // ── The amounts ───────────────────────────────────────────────────────────

    [Fact]
    public void First_Blind_Starts_At_The_Ante_Up_To_The_Stack()
    {
        LegalFor(nameof(FirstBlind)).Should().Be(LegalActions.None with
        {
            CanBlind = true, MinBlind = Ante, MaxBlind = 490m, CanEndBlind = true,
        });
    }

    [Fact]
    public void Next_Blind_Doubles_The_Previous_One()
        => LegalFor(nameof(SecondBlindAfterAnteSizedBlind)).MinBlind.Should().Be(2 * Ante);

    [Fact]
    public void Second_Circle_Blind_Doubles_The_Last_Blind_Not_The_Players_Own_Total()
        => LegalFor(nameof(SecondCircleBlind)).MinBlind.Should().Be(8 * Ante);

    [Fact]
    public void A_Stack_Below_The_Minimum_Blind_Can_Only_End_Blind_Betting()
    {
        var legal = LegalFor(nameof(BlindTooShortToBlind));

        legal.CanBlind.Should().BeFalse();
        legal.CanEndBlind.Should().BeTrue();
    }

    [Fact]
    public void Nothing_To_Call_Is_A_Free_Check_And_Any_Raise()
    {
        LegalFor(nameof(NormalBetNothingToCall)).Should().Be(LegalActions.None with
        {
            CanFold = true, CanCall = true, CallAmount = 0m,
            CanRaise = true, MinRaise = Step, MaxRaise = 490m,
        });
    }

    [Fact]
    public void Facing_A_Raise_The_Call_Is_The_Difference_And_A_Raise_Must_Exceed_It()
    {
        LegalFor(nameof(NormalBetFacingRaise)).Should().Be(LegalActions.None with
        {
            CanFold = true, CanCall = true, CallAmount = 50m,
            CanRaise = true, MinRaise = 50m + Step, MaxRaise = 490m,
        });
    }

    [Fact]
    public void Facing_A_Blind_The_Call_Is_The_Blind()
        => LegalFor(nameof(NormalBetFacingBlind)).CallAmount.Should().Be(Ante);

    [Fact]
    public void A_Stack_Below_The_Call_Can_Only_Fold_Or_Declare_Light()
    {
        LegalFor(nameof(ShortStackFacingRaise)).Should().Be(LegalActions.None with
        {
            CanFold = true, CallAmount = 50m, MinRaise = 50m + Step, MaxRaise = 20m,
            CanDeclareLight = true,
        });
    }

    [Fact]
    public void A_Stack_Equal_To_The_Call_Can_Call_But_Not_Raise()
    {
        var legal = LegalFor(nameof(StackEqualsCall));

        legal.CanCall.Should().BeTrue();
        legal.CanRaise.Should().BeFalse();
        legal.CanDeclareLight.Should().BeFalse();
    }

    [Fact]
    public void Light_Cannot_Be_Declared_Again_In_LightBet()
    {
        var s = LightBetNextActor();
        s.Round.Phase.Should().Be(RoundPhase.LightBet);

        var legal = s.Round.GetLegalActions(s.Actor.PlayerId);

        legal.CanFold.Should().BeTrue();
        legal.CanDeclareLight.Should().BeFalse();
    }

    [Theory]
    [InlineData(nameof(NotTheActorsTurn))]
    [InlineData(nameof(AfterShowdown))]
    public void No_Actions_Off_Turn_Or_Outside_Betting(string scenario)
        => LegalFor(scenario).Should().Be(LegalActions.None);

    [Fact]
    public void No_Actions_Before_The_Cards_Are_Dealt()
    {
        var seats = new List<Seat> { new(PlayerId.New(), 0, 500m), new(PlayerId.New(), 1, 500m) };
        var round = Round.Begin(1, seats, TableRules.Default, Showdown);

        round.GetLegalActions(seats[0].PlayerId).Should().Be(LegalActions.None);
    }

    [Fact]
    public void A_Disconnected_Actor_Gets_No_Actions()
    {
        var s = NormalBetNothingToCall();
        s.Actor.SetDisconnected();

        s.Round.GetLegalActions(s.Actor.PlayerId).Should().Be(LegalActions.None);
    }

    [Fact]
    public void Only_The_Current_Actor_Can_End_Blind_Betting()
    {
        var s = NotTheActorsTurn();

        var act = () => s.Round.EndBlindBetting(s.Actor.PlayerId);

        act.Should().Throw<InvalidOperationException>().WithMessage("Не е твой ред.");
        s.Round.Phase.Should().Be(RoundPhase.BlindBet);
    }
}

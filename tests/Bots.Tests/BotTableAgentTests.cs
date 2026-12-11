using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Svara.Bots.Game;
using Svara.Bots.Play;

namespace Svara.Bots.Tests;

/// <summary>The agent's timing: when a bot acts, votes, starts rounds and handles Svarkas.</summary>
public sealed class BotTableAgentTests : IDisposable
{
    private const string Me    = "b0000000-0000-0000-0000-000000000001";
    private const string OtherBot = "b0000000-0000-0000-0000-000000000002";
    private const string Human = "a0000000-0000-0000-0000-000000000009";

    private readonly FakeTimeProvider _time    = new(new DateTimeOffset(2026, 9, 26, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingActions _actions = new();
    private readonly List<string>     _reseats = [];
    private readonly BotTableAgent    _agent;
    private IBotStrategy _strategy = new ScriptedStrategy(new BotAction.Call(), joinSvarka: true);
    private bool _wanted = true;

    public BotTableAgentTests()
        => _agent = new BotTableAgent(Me, Me, _actions, new DelegatingStrategy(() => _strategy),
            _time, new Random(1), () => _wanted, _reseats.Add, NullLogger.Instance);

    public void Dispose() => _agent.Dispose();

    // ── fakes ────────────────────────────────────────────────────────────────

    private sealed class RecordingActions : ITableActions
    {
        public List<string> Calls { get; } = [];
        public Func<BotAction, Task>? OnPerform { get; set; }

        public Task PerformAsync(BotAction action, CancellationToken ct)
        {
            Calls.Add(action.GetType().Name);
            return OnPerform?.Invoke(action) ?? Task.CompletedTask;
        }
        public Task RequestStartRoundAsync(CancellationToken ct)          { Calls.Add("RequestStartRound"); return Task.CompletedTask; }
        public Task VoteStartRoundAsync(bool accept, CancellationToken ct) { Calls.Add($"Vote:{accept}"); return Task.CompletedTask; }
        public Task FinalizeStartRoundAsync(CancellationToken ct)         { Calls.Add("FinalizeStartRound"); return Task.CompletedTask; }
        public Task RegisterSvarkaJoinAsync(bool join, CancellationToken ct) { Calls.Add($"SvarkaJoin:{join}"); return Task.CompletedTask; }
        public Task ContinueSvarkaAsync(CancellationToken ct)             { Calls.Add("ContinueSvarka"); return Task.CompletedTask; }
    }

    private sealed class ScriptedStrategy(BotAction action, bool joinSvarka) : IBotStrategy
    {
        public BotAction Decide(BotDecisionContext context) => action;
        public bool JoinSvarka(decimal entryFee, decimal chips) => joinSvarka;
    }

    private sealed class DelegatingStrategy(Func<IBotStrategy> current) : IBotStrategy
    {
        public BotAction Decide(BotDecisionContext context) => current().Decide(context);
        public bool JoinSvarka(decimal entryFee, decimal chips) => current().JoinSvarka(entryFee, chips);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static readonly LegalActionsView MyOptions = new(
        false, 0, 0, false, CanFold: true, CanCall: true, CallAmount: 10m,
        CanRaise: true, MinRaise: 10.01m, MaxRaise: 190m, CanDeclareLight: false);

    private static TableStateView State(
        string phase, string? actor = null, decimal pot = 30m, decimal myChips = 190m,
        IReadOnlyList<string>? svarkaWinners = null, bool humanSeated = false)
    {
        var seats = new List<SeatView>
        {
            new(Me, "Pesho", myChips, "Active", IsBot: true),
            new(OtherBot, "Gosho", 190m, "Active", IsBot: true),
        };
        if (humanSeated) seats.Add(new SeatView(Human, "ivan", 190m, "Active", IsBot: false));
        return new TableStateView("t1", phase, pot, 10m, "SevensBeat", true, seats,
            actor, actor is null ? null : MyOptions, svarkaWinners);
    }

    private async Task AdvanceAsync(TimeSpan by)
    {
        // Step in small increments so timers created by earlier timers also fire.
        var step = TimeSpan.FromMilliseconds(500);
        for (var elapsed = TimeSpan.Zero; elapsed < by; elapsed += step)
        {
            _time.Advance(step);
            await Task.Delay(1);
        }
        await Task.Delay(20);
    }

    // ── turns ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Acts_Once_On_Its_Turn_After_Thinking()
    {
        _agent.OnTableUpdated(State("NormalBet", actor: Me));
        _agent.OnTableUpdated(State("NormalBet", actor: Me)); // the same turn broadcast again

        await AdvanceAsync(BotTableAgent.MinThink - TimeSpan.FromMilliseconds(600));
        _actions.Calls.Should().BeEmpty("a bot thinks before it acts");

        await AdvanceAsync(BotTableAgent.MaxThink);
        _actions.Calls.Should().Equal("Call");
    }

    // Game broadcasts the new hand's state before it sends the cards. Found live: the first actor
    // of every hand treated its turn as stale once its cards arrived, and the server's 30 s
    // turn timeout acted for it.
    [Fact]
    public async Task Still_Acts_When_Its_Cards_Arrive_After_Its_Turn_Began()
    {
        _agent.OnTableUpdated(State("Complete"));
        _agent.OnTableUpdated(State("BlindBet", actor: Me));
        _agent.OnHandDealt([new CardView("Hearts", "Ace"), new CardView("Spades", "Ace"), new CardView("Clubs", "Seven")]);

        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().Equal("Call");
    }

    [Fact]
    public async Task Does_Not_Act_When_The_Turn_Moved_On_While_Thinking()
    {
        _agent.OnTableUpdated(State("NormalBet", actor: Me));
        _agent.OnTableUpdated(State("NormalBet", actor: OtherBot)); // e.g. the turn timed out

        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_Refused_Action_Falls_Back_To_The_Safest_Legal_One()
    {
        _strategy = new ScriptedStrategy(new BotAction.Raise(50m), joinSvarka: false);
        _actions.OnPerform = action => action is BotAction.Raise
            ? Task.FromException(new InvalidOperationException("refused"))
            : Task.CompletedTask;

        _agent.OnTableUpdated(State("NormalBet", actor: Me));
        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().Equal("Raise", "Fold");
    }

    // ── starting rounds ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_Leading_Bot_Starts_The_Next_Hand_After_The_Result_Was_Shown()
    {
        _agent.OnTableUpdated(State("Complete"));

        await AdvanceAsync(BotTableAgent.AfterHandPause - TimeSpan.FromSeconds(1));
        _actions.Calls.Should().NotContain("RequestStartRound", "the finished hand stays on screen first");

        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));
        _actions.Calls.Should().ContainSingle(c => c == "RequestStartRound");
    }

    [Fact]
    public async Task A_Bot_That_Is_Not_The_Leader_Never_Starts_A_Hand()
    {
        using var follower = new BotTableAgent(OtherBot, OtherBot, _actions, _strategy,
            _time, new Random(1), () => true, _reseats.Add, NullLogger.Instance);

        follower.OnTableUpdated(State("Complete"));
        await AdvanceAsync(TimeSpan.FromSeconds(60));

        _actions.Calls.Should().NotContain("RequestStartRound");
    }

    [Fact]
    public async Task Votes_Yes_When_Someone_Else_Asks_To_Start()
    {
        _agent.OnTableUpdated(State("Complete", humanSeated: true));
        _agent.OnStartRoundRequested(new StartRoundRequestedView(Human, TimeoutSeconds: 30));

        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().Contain("Vote:True");
    }

    [Fact]
    public async Task The_Leader_Closes_A_Vote_Nobody_Finished_But_Not_One_That_Started()
    {
        _agent.OnTableUpdated(State("Complete", humanSeated: true));
        _agent.OnStartRoundRequested(new StartRoundRequestedView(Human, TimeoutSeconds: 30));
        await AdvanceAsync(TimeSpan.FromSeconds(32));
        _actions.Calls.Should().Contain("FinalizeStartRound");

        _actions.Calls.Clear();
        _agent.OnStartRoundRequested(new StartRoundRequestedView(Human, TimeoutSeconds: 30));
        _agent.OnTableUpdated(State("BlindBet", humanSeated: true)); // everyone answered; the hand began
        await AdvanceAsync(TimeSpan.FromSeconds(32));
        _actions.Calls.Should().NotContain("FinalizeStartRound");
    }

    [Fact]
    public async Task A_Bot_Too_Short_To_Keep_Playing_Asks_To_Buy_In_Again()
    {
        _agent.OnTableUpdated(State("Complete", myChips: 15m)); // ante 10: under two antes

        await AdvanceAsync(BotTableAgent.AfterHandPause + BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _reseats.Should().ContainSingle();
        _actions.Calls.Should().NotContain("RequestStartRound");
    }

    // ── making room for people ───────────────────────────────────────────────

    [Fact]
    public void An_Unwanted_Bot_Leaves_As_Soon_As_The_Table_Is_Between_Hands()
    {
        _wanted = false;

        _agent.OnTableUpdated(State("Complete", humanSeated: true));

        _reseats.Should().Equal("no longer wanted here: people sat down, or the admin limit");
    }

    [Fact]
    public void An_Unwanted_Bot_Finishes_The_Hand_In_Progress_First()
    {
        _agent.OnTableUpdated(State("NormalBet", humanSeated: true));
        _wanted = false;
        _agent.ReconsiderSeat();

        _reseats.Should().BeEmpty("a bot never walks out in the middle of a hand");

        _agent.OnTableUpdated(State("Complete", humanSeated: true));
        _reseats.Should().Equal("no longer wanted here: people sat down, or the admin limit");
    }

    [Fact]
    public void A_Bot_Already_Between_Hands_Leaves_When_It_Is_Told_It_Is_Not_Wanted()
    {
        _agent.OnTableUpdated(State("Complete", humanSeated: true));
        _wanted = false;

        _agent.ReconsiderSeat();
        _agent.ReconsiderSeat();

        _reseats.Should().ContainSingle("it asks to leave once");
    }

    [Fact]
    public async Task A_Leaving_Leader_Does_Not_Start_Another_Hand()
    {
        _wanted = false;
        _agent.OnTableUpdated(State("Complete", humanSeated: true));

        await AdvanceAsync(BotTableAgent.AfterHandPause + BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().NotContain("RequestStartRound");
    }

    // ── Svarka ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Answers_A_Svarka_Join_Window_With_Its_Decision()
    {
        _agent.OnTableUpdated(State("Svarka"));
        _agent.OnSvarkaJoinWindow(new SvarkaJoinWindowView(EntryFee: 20m, TimeoutSeconds: 15));

        await AdvanceAsync(BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().Contain("SvarkaJoin:True");
    }

    [Fact]
    public async Task A_Tied_Bot_Continues_The_Svarka_After_The_Join_Window()
    {
        _agent.OnTableUpdated(State("Svarka", svarkaWinners: [Me, OtherBot]));

        await AdvanceAsync(TimeSpan.FromSeconds(15));
        _actions.Calls.Should().NotContain("ContinueSvarka", "the others get their 15 s join window first");

        await AdvanceAsync(BotTableAgent.SvarkaContinueDelay + BotTableAgent.MaxThink - TimeSpan.FromSeconds(14));
        _actions.Calls.Should().ContainSingle(c => c == "ContinueSvarka");
    }

    // Seen in prod: two tied bots both called ContinueSvarka; the second got "only a tied player can
    // continue" because the first had already continued it.
    [Fact]
    public async Task Only_One_Tied_Bot_Continues_The_Svarka()
    {
        using var otherTiedBot = new BotTableAgent(OtherBot, OtherBot, _actions, _strategy,
            _time, new Random(1), () => true, _reseats.Add, NullLogger.Instance);

        _agent.OnTableUpdated(State("Svarka", svarkaWinners: [Me, OtherBot]));
        otherTiedBot.OnTableUpdated(State("Svarka", svarkaWinners: [Me, OtherBot]));
        await AdvanceAsync(BotTableAgent.SvarkaContinueDelay + BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().ContainSingle(c => c == "ContinueSvarka");
    }

    [Fact]
    public async Task A_Svarka_Already_Continued_Is_Left_Alone()
    {
        _agent.OnTableUpdated(State("Svarka", svarkaWinners: [Me, OtherBot]));
        _agent.OnTableUpdated(State("BlindBet")); // someone continued it

        await AdvanceAsync(BotTableAgent.SvarkaContinueDelay + BotTableAgent.MaxThink + TimeSpan.FromSeconds(1));

        _actions.Calls.Should().NotContain("ContinueSvarka");
    }
}

using Svara.Bots.Game;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots.Play;

/// <summary>
/// Plays one bot's seat: reacts to the table's events like a player at a browser would — acts on
/// its turn after a short "thinking" pause, votes to start rounds, starts them itself when the
/// table is idle, and decides on Svarkas. It never acts on stale state: every delayed action checks
/// again that it is still due. When its seat is no longer wanted (people sat down) it leaves, but
/// only between hands — never in the middle of one.
/// </summary>
internal sealed class BotTableAgent : IDisposable
{
    // A human-looking pause before acting; well under Game's 30 s turn timeout.
    internal static readonly TimeSpan MinThink = TimeSpan.FromSeconds(1.5);
    internal static readonly TimeSpan MaxThink = TimeSpan.FromSeconds(4);

    // After a hand, leave the result on screen for a while (the browser hides "Нов кръг" for 10 s).
    internal static readonly TimeSpan AfterHandPause = TimeSpan.FromSeconds(12);
    internal static readonly TimeSpan IdleRecheck    = TimeSpan.FromSeconds(20);

    // Svarka: tied players continue once the others' 15 s join window has passed.
    internal static readonly TimeSpan SvarkaContinueDelay = TimeSpan.FromSeconds(17);

    private static readonly string[] IdlePhases = ["None", "Waiting", "Complete"];

    private readonly string        _account;
    private readonly string        _playerId;
    private readonly ITableActions _actions;
    private readonly IBotStrategy  _strategy;
    private readonly TimeProvider  _time;
    private readonly Random        _random;
    private readonly Func<bool>     _isWanted;
    private readonly Action<string> _requestLeave;
    private readonly ILogger       _logger;

    private readonly CancellationTokenSource _life = new();
    private readonly List<Task> _scheduled = [];
    private readonly object _gate = new();

    private TableStateView?      _state;
    private IReadOnlyList<Card>? _hand;
    // Counts hands (and Svarka continuations) by the table entering BlindBet — not by HandDealt,
    // which can arrive after the TableUpdated that makes it the bot's turn.
    private int     _handNumber;
    private string? _handledTurn;
    private int     _handledSvarkaHand = -1;
    private bool    _idleCheckScheduled;
    private bool    _leaving;
    private DateTimeOffset _idleSince;
    private DateTimeOffset _votePendingUntil = DateTimeOffset.MinValue;

    public BotTableAgent(
        string account, string playerId, ITableActions actions, IBotStrategy strategy,
        TimeProvider time, Random random, Func<bool> isWanted, Action<string> requestLeave, ILogger logger)
    {
        _account       = account;
        _playerId      = playerId;
        _actions       = actions;
        _strategy      = strategy;
        _time          = time;
        _random        = random;
        _isWanted      = isWanted;
        _requestLeave  = requestLeave;
        _logger        = logger;
    }

    public TableStateView? State => _state;

    // ── events from the table ────────────────────────────────────────────────

    public void OnHandDealt(IReadOnlyList<CardView> cards)
    {
        lock (_gate)
        {
            _hand = cards.Select(c => Card.Of(Enum.Parse<Suit>(c.Suit), Enum.Parse<Rank>(c.Rank))).ToList();
        }
    }

    public void OnTableUpdated(TableStateView state)
    {
        lock (_gate)
        {
            if (IsIdle(state) && (_state is null || !IsIdle(_state)))
                _idleSince = _time.GetUtcNow();
            if (state.Phase == "BlindBet" && _state?.Phase != "BlindBet")
                _handNumber++;
            _state = state;

            if (state.CurrentActorId == _playerId && state.CurrentActorOptions is not null)
            {
                var turn = TurnKey(state);
                if (turn != _handledTurn)
                {
                    _handledTurn = turn;
                    Schedule(ThinkTime(), () => ActAsync(turn));
                }
            }

            if (state.Phase == "Svarka" && ContinuesSvarka(state) && _handledSvarkaHand != _handNumber)
            {
                _handledSvarkaHand = _handNumber;
                Schedule(SvarkaContinueDelay + ThinkTime(), ContinueSvarkaAsync);
            }

            if (IsIdle(state))
            {
                _hand = null;
                if (LeaveIfUnwanted()) return;
                if (!_idleCheckScheduled)
                {
                    _idleCheckScheduled = true;
                    var pause = state.Phase == "Complete" ? AfterHandPause : TimeSpan.Zero;
                    Schedule(pause + ThinkTime(), IdleCheckAsync);
                }
            }
            else
            {
                _votePendingUntil = DateTimeOffset.MinValue;
            }
        }
    }

    public void OnStartRoundRequested(StartRoundRequestedView request)
    {
        lock (_gate)
        {
            var timeout = TimeSpan.FromSeconds(request.TimeoutSeconds);
            _votePendingUntil = _time.GetUtcNow() + timeout;

            if (request.RequesterId != _playerId && MySeat() is { Chips: > 0 })
                Schedule(ThinkTime(), () => _actions.VoteStartRoundAsync(true, _life.Token));

            // Someone has to close the vote if a player never answers (the browser does this on
            // its countdown; with nobody's browser at the table, the leading bot does).
            if (IsLeader())
                Schedule(timeout + TimeSpan.FromSeconds(1), FinalizeIfStillPendingAsync);
        }
    }

    /// <summary>The number of wanted bots changed: leave now if the table is between hands.</summary>
    public void ReconsiderSeat()
    {
        lock (_gate)
            if (_state is { } state && IsIdle(state))
                LeaveIfUnwanted();
    }

    public void OnStartRoundCancelled()
    {
        lock (_gate) _votePendingUntil = DateTimeOffset.MinValue;
    }

    public void OnSvarkaJoinWindow(SvarkaJoinWindowView window)
    {
        var chips = MySeat()?.Chips ?? 0m;
        var join  = _strategy.JoinSvarka(window.EntryFee, chips);
        Schedule(ThinkTime(), () => _actions.RegisterSvarkaJoinAsync(join, _life.Token));
    }

    // ── decisions ────────────────────────────────────────────────────────────

    private async Task ActAsync(string turn)
    {
        BotDecisionContext context;
        lock (_gate)
        {
            // The turn moved on while thinking (a timeout, a reconnect, a new broadcast).
            if (_state is not { } state || state.CurrentActorId != _playerId
                || state.CurrentActorOptions is not { } options || TurnKey(state) != turn)
                return;

            context = new BotDecisionContext(
                state.Phase, _hand, RulesOf(state), options,
                MySeat()?.Chips ?? 0m, state.Pot, state.AnteAmount);
        }

        var action = _strategy.Decide(context);
        try
        {
            await _actions.PerformAsync(action, _life.Token);
            _logger.LogDebug("Bot {Account}: {Action} in {Phase}.", _account, action, context.Phase);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Should not happen with server-computed legal actions; fall back to the safest move.
            var fallback = ThresholdStrategy.EnsureLegal(new BotAction.Fold(), context.Options);
            _logger.LogWarning(ex, "Bot {Account}: {Action} was refused; trying {Fallback}.", _account, action, fallback);
            await _actions.PerformAsync(fallback, _life.Token);
        }
    }

    private async Task IdleCheckAsync()
    {
        bool request;
        lock (_gate)
        {
            _idleCheckScheduled = false;
            if (_state is not { } state || !IsIdle(state)) return;
            if (LeaveIfUnwanted()) return;

            var me = MySeat();
            if (me is null) return;

            // Leave a finished hand on screen for a while before asking for the next one.
            var shown = _time.GetUtcNow() - _idleSince;
            if (state.Phase == "Complete" && shown < AfterHandPause)
            {
                _idleCheckScheduled = true;
                Schedule(AfterHandPause - shown, IdleCheckAsync);
                return;
            }

            // Out of chips: leave and buy in again rather than sit there unable to play.
            if (me.Chips < state.AnteAmount * 2)
            {
                Leave($"stack {me.Chips} is too low to keep playing; buying in again");
                return;
            }

            var funded = state.Seats.Count(s => s.Chips >= state.AnteAmount);
            request = funded >= 2 && IsLeader() && _time.GetUtcNow() >= _votePendingUntil;

            // Keep checking while the table stays idle (a vote that went nowhere, a player who left).
            _idleCheckScheduled = true;
            Schedule(IdleRecheck, IdleCheckAsync);
        }

        if (request)
            await _actions.RequestStartRoundAsync(_life.Token);
    }

    private async Task FinalizeIfStillPendingAsync()
    {
        if (_time.GetUtcNow() >= _votePendingUntil && _votePendingUntil != DateTimeOffset.MinValue)
            await _actions.FinalizeStartRoundAsync(_life.Token);
    }

    private async Task ContinueSvarkaAsync()
    {
        lock (_gate)
            if (_state?.Phase != "Svarka") return; // continued already (by a click or the server)
        await _actions.ContinueSvarkaAsync(_life.Token);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    // Of the tied bots, only the one with the lowest id continues the Svarka: two tied bots racing
    // each other got "only a tied player can continue" for the second call (seen in prod). If it
    // fails, the server continues on its own after 30 s (F3).
    private bool ContinuesSvarka(TableStateView state)
    {
        if (state.SvarkaWinnerIds?.Contains(_playerId) != true) return false;
        var tiedBots = state.Seats.Where(s => s.IsBot && state.SvarkaWinnerIds.Contains(s.PlayerId)).Select(s => s.PlayerId);
        return tiedBots.Order(StringComparer.Ordinal).FirstOrDefault() == _playerId;
    }

    // Called under _gate, only between hands.
    private bool LeaveIfUnwanted()
    {
        if (_isWanted()) return false;
        Leave("no longer wanted here: people sat down, or the admin limit");
        return true;
    }

    private void Leave(string reason)
    {
        if (_leaving) return;
        _leaving = true;
        _requestLeave(reason);
    }

    private SeatView? MySeat() => _state?.Seats.FirstOrDefault(s => s.PlayerId == _playerId);

    // One bot per table starts rounds and closes votes: the seated bot with the lowest id, so
    // several bots never race each other to do it.
    private bool IsLeader() =>
        _state?.Seats.Where(s => s.IsBot).Select(s => s.PlayerId).Order(StringComparer.Ordinal).FirstOrDefault() == _playerId;

    private static bool IsIdle(TableStateView state) => IdlePhases.Contains(state.Phase);

    private string TurnKey(TableStateView state)
    {
        var o = state.CurrentActorOptions!;
        return $"{_handNumber}|{state.Phase}|{state.Pot}|{o.CallAmount}|{o.MinBlind}|{o.MinRaise}";
    }

    private static TableRules RulesOf(TableStateView state) =>
        TableRules.Create(Enum.Parse<ThreeSevensVariant>(state.ThreeSevensVariant), state.TwoSevensEnabled);

    private TimeSpan ThinkTime() =>
        MinThink + (MaxThink - MinThink) * _random.NextDouble();

    private void Schedule(TimeSpan delay, Func<Task> work)
    {
        var task = RunAfterAsync(delay, work);
        lock (_scheduled)
        {
            _scheduled.RemoveAll(t => t.IsCompleted);
            _scheduled.Add(task);
        }
    }

    private async Task RunAfterAsync(TimeSpan delay, Func<Task> work)
    {
        try
        {
            await Task.Delay(delay, _time, _life.Token);
            await work();
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested)
        {
            // The seat is gone; nothing left to do.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bot {Account}: a table action failed.", _account);
        }
    }

    /// <summary>For tests: completes once every action scheduled so far has run.</summary>
    internal Task WhenScheduledWorkDoneAsync()
    {
        lock (_scheduled) return Task.WhenAll(_scheduled.ToList());
    }

    // Cancel only: scheduled work may still be finishing and reading the token.
    public void Dispose() => _life.Cancel();
}

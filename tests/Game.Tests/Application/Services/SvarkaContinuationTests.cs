using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Svara.Game.Hubs;
using Svara.Game.Infrastructure;

namespace Svara.Game.Tests.Application.Services;

/// <summary>
/// F3: a Svarka never stalls the table. Three seated players, p1 and p2 tied (pot 150 → entry fee
/// 75), p3 registered to join.
/// </summary>
public sealed class SvarkaContinuationTests
{
    private static readonly TimeSpan ShortDelay = TimeSpan.FromMilliseconds(200);

    private readonly SpyShowdownService      _showdown = new(new HandScorer());
    private readonly TableManager            _tables;
    private readonly InMemorySeatEscrowStore _escrow   = new();
    private readonly SpyChipsService         _chips    = new();
    private readonly SvarkaContinuationService _continuation;
    private readonly SvarkaTimeoutService    _timeout;
    private readonly Table    _table;
    private readonly PlayerId _p1 = PlayerId.New();
    private readonly PlayerId _p2 = PlayerId.New();
    private readonly PlayerId _p3 = PlayerId.New();

    public SvarkaContinuationTests()
    {
        _tables = new TableManager(_showdown);
        var hub        = Substitute.For<IHubContext<GameHub>>();
        var settlement = new TableSettlementService(_tables, _chips, _escrow, new SpySessionService(), hub,
            NullLogger<TableSettlementService>.Instance);

        // The timeout resolves the continuation from a scope, exactly as in the app.
        var services = new ServiceCollection();
        services.AddSingleton<ISvarkaContinuationService>(_ => _continuation!);
        _timeout = new SvarkaTimeoutService(_tables, services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SvarkaTimeoutService>.Instance, ShortDelay);

        _continuation = new SvarkaContinuationService(_tables, Substitute.For<ISvetloOutcomeService>(), settlement,
            _timeout, new TableBroadcaster(_tables, Substitute.For<ITurnTimeoutService>(), hub), hub);

        _table = _tables.CreateTable(TableRules.Default, PlayerId.New(), "Админ", "маса");
        _table.Join(_p1, 500m);
        _table.Join(_p2, 500m);
        _table.Join(_p3, 500m);
    }

    private Seat SeatOf(PlayerId playerId) => _table.Seats.First(s => s.PlayerId == playerId);

    /// <summary>Plays a hand to a p1/p2 tie (everyone in for 50) and starts the Svarka clock.</summary>
    private Round StartSvarka(bool p3Joins = true)
    {
        var seats = _table.Seats.ToList();
        var round = _table.StartRound();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(SeatOf(round.CurrentActorId!.Value), BetAction.Raise, 40m);
        while (round.CurrentActorId.HasValue)
            round.PlaceBet(SeatOf(round.CurrentActorId.Value), BetAction.Call, 0m);
        _showdown.ForceNextTieBetween(_p1, _p2);
        round.Showdown(_table.Seats.Where(s => s.IsActive).ToList(), TableRules.Default);
        round.Phase.Should().Be(RoundPhase.Svarka);

        _tables.StoreSvarkaWinners(_table.Id, [_p1.Value.ToString(), _p2.Value.ToString()]);
        if (p3Joins) _tables.RegisterSvarkaJoin(_table.Id, _p3);
        _timeout.Arm(_table);
        return round;
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(20);
    }

    [Fact]
    public async Task Nobody_Continues_So_The_Server_Does_After_The_Timeout()
    {
        var svarka = StartSvarka();

        await WaitUntilAsync(() => _table.CurrentRound != svarka);

        _table.CurrentRound.Should().NotBeSameAs(svarka, "the Svarka must not stall the table");
        _table.CurrentRound!.Phase.Should().Be(RoundPhase.BlindBet);
        SeatOf(_p3).Chips.Should().Be(375m, "the registered joiner paid the 75 entry fee");
        _tables.GetSvarkaWinners(_table.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task The_Timeout_Does_Nothing_When_A_Tied_Player_Continued_First()
    {
        var svarka = StartSvarka();

        (await _continuation.ContinueAsync(_table, svarka, [])).Should().BeTrue();
        var continued = _table.CurrentRound;
        await Task.Delay(ShortDelay * 3);

        _table.CurrentRound.Should().BeSameAs(continued, "the timer must not continue it a second time");
        SeatOf(_p3).Chips.Should().Be(375m);
    }

    [Fact]
    public async Task A_Stale_Continuation_Of_An_Older_Svarka_Does_Nothing()
    {
        var svarka = StartSvarka();
        await _continuation.ContinueAsync(_table, svarka, []);
        var after  = _table.CurrentRound;
        var stacks = _table.Seats.ToDictionary(s => s.PlayerId, s => s.Chips);

        (await _continuation.ContinueAsync(_table, svarka, [])).Should().BeFalse();

        _table.CurrentRound.Should().BeSameAs(after);
        _table.Seats.ToDictionary(s => s.PlayerId, s => s.Chips).Should().BeEquivalentTo(stacks);
    }

    [Fact]
    public async Task A_Click_Racing_The_Timeout_Charges_The_Joiner_Exactly_Once()
    {
        var svarka = StartSvarka();

        var results = await Task.WhenAll(
            _continuation.ContinueAsync(_table, svarka, []),
            _continuation.ContinueAsync(_table, svarka, []));

        results.Count(continued => continued).Should().Be(1);
        SeatOf(_p3).Chips.Should().Be(375m);
        _table.CurrentRound!.Pot.Total.Should().Be(225m, "150 carried over + one 75 entry fee");
    }

    [Fact]
    public async Task Continuing_Refreshes_The_Seat_Escrow_Like_A_Normal_Continuation()
    {
        var svarka = StartSvarka();

        await _continuation.ContinueAsync(_table, svarka, []);

        var escrow = (await _escrow.GetAllAsync()).ToDictionary(e => e.PlayerId, e => e.Amount);
        escrow.Should().BeEquivalentTo(new Dictionary<PlayerId, decimal> { [_p1] = 500m, [_p2] = 500m, [_p3] = 500m },
            "every seat's stack at hand start — the chain began with 500 each");
    }

    // ── A Svarka fewer than two players can play ─────────────────────────────

    [Fact]
    public async Task The_Only_Tied_Player_Left_Wins_The_Pot_Uncontested()
    {
        var svarka = StartSvarka(p3Joins: false);
        _table.Leave(_p2);

        (await _continuation.ContinueAsync(_table, svarka, [])).Should().BeTrue();

        svarka.Phase.Should().Be(RoundPhase.Complete);
        SeatOf(_p1).Chips.Should().Be(600m, "450 left + the whole 150 pot");
        SeatOf(_p3).Chips.Should().Be(450m, "a non-joiner pays nothing");
        (await _escrow.GetAllAsync()).Single(e => e.PlayerId == _p1).Amount.Should().Be(600m);
        _tables.GetSvarkaWinners(_table.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task A_Joiner_Who_Is_The_Only_Player_Left_Wins_Without_Paying_The_Fee()
    {
        var svarka = StartSvarka();
        _table.Leave(_p1);
        _table.Leave(_p2);

        await _continuation.ContinueAsync(_table, svarka, []);

        SeatOf(_p3).Chips.Should().Be(600m, "450 + the 150 pot, and no 75 entry fee for a Svarka never played");
    }

    [Fact]
    public async Task With_Nobody_Left_To_Play_It_The_Svarka_Is_Voided_For_Everyone()
    {
        var svarka = StartSvarka(p3Joins: false);
        _table.Leave(_p1);
        _table.Leave(_p2);
        _chips.Clear();

        await _continuation.ContinueAsync(_table, svarka, []);

        svarka.Phase.Should().Be(RoundPhase.Complete);
        SeatOf(_p3).Chips.Should().Be(500m, "the seated contributor gets their 50 back into the stack");
        _chips.Calls.Should().BeEquivalentTo(new[] { (_p1, 50m), (_p2, 50m) },
            "the tied players who left get their share back into their accounts");
        (await _escrow.GetAllAsync()).Single(e => e.PlayerId == _p3).Amount.Should().Be(500m);
    }

    [Fact]
    public void Arming_Outside_A_Svarka_Does_Nothing()
    {
        var act = () => _timeout.Arm(_table);

        act.Should().NotThrow();
        _table.CurrentRound.Should().BeNull();
    }
}

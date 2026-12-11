using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// Exercises <see cref="ITurnTimeoutHandler"/> directly — the piece <see cref="ITurnTimeoutService"/>
/// invokes once its real (40 s) backstop timer elapses. Calling it straight from the test avoids an
/// actual 40-second wait while still going through the exact same DI-wired dependencies the real
/// timer uses, so these tests verify the server-side backstop's behaviour: a player whose own client
/// never sends a decision (frozen tab, backgrounded mobile browser, etc.) no longer stalls the table
/// forever, because the server applies the default action on their behalf.
/// </summary>
public sealed class TurnTimeoutTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection            _connection = null!;
    private Channel<TableStateDto>   _updates    = null!;
    private readonly Guid            _player1Id  = Guid.NewGuid();

    public TurnTimeoutTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates = Channel.CreateUnbounded<TableStateDto>();

        _connection = BuildConnection(_player1Id);
        _connection.On<TableStateDto>("TableUpdated", s => _updates.Writer.TryWrite(s));
        await _connection.StartAsync();
    }

    public async Task DisposeAsync()
        => await _connection.DisposeAsync();

    // ── helpers ───────────────────────────────────────────────────────────────

    private HubConnection BuildConnection(Guid playerId)
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/gamehub?playerId={playerId}", options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

    private static CreateTableRequest DefaultRequest(decimal ante = 10m) => new(
        ThreeSevensVariant.SevensBeat,
        TwoSevensEnabled: true,
        MaxBlindCircles: 2,
        AnteAmount: ante);

    private async Task<TableStateDto> WaitForUpdateAsync(Func<TableStateDto, bool>? predicate = null)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await foreach (var state in _updates.Reader.ReadAllAsync(cts.Token))
            {
                if (predicate is null || predicate(state))
                    return state;
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("Timed out waiting for matching TableUpdated.");
        }
        throw new InvalidOperationException("Channel closed without matching state.");
    }

    private async Task<string> CreateTableAsync()
    {
        await _connection.InvokeAsync("CreateTable", DefaultRequest());
        var state = await WaitForUpdateAsync();
        return state.TableId;
    }

    /// <summary>Simulates the real 40-second backstop firing, without waiting for it.</summary>
    private async Task FireTimeoutAsync(string tableId, Guid actorId, RoundPhase phase)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ITurnTimeoutHandler>();
        await handler.HandleTimeoutAsync(new TableId(Guid.Parse(tableId)), new PlayerId(actorId), phase);
    }

    // ── BlindBet timeout ──────────────────────────────────────────────────────

    [Fact]
    public async Task HandleTimeoutAsync_Skips_Blind_Betting_When_Current_Actor_Never_Decides()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await _connection.InvokeAsync("StartRound", tableId);

            // dealer=0 → BlindBet's first actor is secondConn (pos:1) — same turn order the
            // existing PlaceBlindBet/EndBlindBetting tests rely on.
            var blindState = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            blindState.CurrentActorId.Should().NotBeNull();

            await FireTimeoutAsync(tableId, Guid.Parse(blindState.CurrentActorId!), RoundPhase.BlindBet);

            var state = await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            state.Phase.Should().Be("NormalBet");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── NormalBet timeout ─────────────────────────────────────────────────────

    [Fact]
    public async Task HandleTimeoutAsync_Folds_Current_Actor_And_Awards_Pot_To_Sole_Survivor()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // dealer=0 → NormalBet first actor is secondConn (pos:1); raise so _connection faces
            // a real call amount — a fold on timeout must be an actual Fold, not a free check.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 20m);

            var raisedState = await WaitForUpdateAsync(s => s.CurrentActorId == _player1Id.ToString());

            await FireTimeoutAsync(tableId, _player1Id, RoundPhase.NormalBet);

            var state = await WaitForUpdateAsync(s => s.Phase == "Complete");
            state.Seats.Should().Contain(s => s.PlayerId == _player1Id.ToString() && s.Status == "Folded");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── Stale timer ───────────────────────────────────────────────────────────

    [Fact]
    public async Task HandleTimeoutAsync_Is_A_NoOp_When_The_Round_Already_Moved_On()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);

            var blindState = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            var staleActorId = Guid.Parse(blindState.CurrentActorId!);

            // The real actor already acted — the round has moved to NormalBet by the time this
            // (now stale) timer would have fired.
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");

            // Firing the stale BlindBet timeout must not throw and must not mutate the round
            // (asserted by the fact that nothing raises and the phase stays NormalBet below).
            await FireTimeoutAsync(tableId, staleActorId, RoundPhase.BlindBet);

            // Give any (unexpected) broadcast a moment to arrive, then confirm the state is
            // unchanged from what EndBlindBetting already produced.
            await _connection.InvokeAsync("RequestTableState", tableId);
            var state = await WaitForUpdateAsync(s => true);
            state.Phase.Should().Be("NormalBet");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }
}

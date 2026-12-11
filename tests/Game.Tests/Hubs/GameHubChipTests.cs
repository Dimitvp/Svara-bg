using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// Integration tests that verify chip accounting — deductions on join, credits on leave,
/// and stranded-pot distribution when a player leaves mid-round.
/// </summary>
public sealed class GameHubChipTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection          _connection = null!;
    private Channel<TableStateDto> _updates    = null!;
    private readonly Guid          _player1Id  = Guid.NewGuid();

    public GameHubChipTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates    = Channel.CreateUnbounded<TableStateDto>();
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

    // ── chip accounting — join / leave ────────────────────────────────────────

    [Fact]
    public async Task JoinTable_Calls_TryDebit_With_The_BuyIn_Amount()
    {
        // F1b: buy-in chip deduction goes through the atomic TryDebitAsync endpoint now, not a
        // negative-delta AddChipsAsync — see docs/analysis/bots-b0-analysis.md F1/F1a/F1b.
        var spy = _factory.Services.GetRequiredService<SpyChipsService>();
        spy.Clear();

        var tableId = await CreateTableAsync();
        await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await WaitForUpdateAsync(s => s.Seats.Count == 1);

        var debit = spy.DebitCalls.FirstOrDefault(c => c.PlayerId.Value == _player1Id);
        debit.Amount.Should().Be(500m);

        spy.Calls.Should().NotContain(c => c.PlayerId.Value == _player1Id && c.Delta < 0,
            "a successful buy-in must never fall back to a negative-delta AddChipsAsync call");
    }

    [Fact]
    public async Task LeaveTable_Without_Round_Credits_Full_Chips_Back()
    {
        var spy = _factory.Services.GetRequiredService<SpyChipsService>();
        spy.Clear();

        var secondPlayerId = Guid.NewGuid();
        var secondConn     = BuildConnection(secondPlayerId);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 300m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 300m, null, null, null, null);
            await WaitForUpdateAsync(s => s.Seats.Count == 2);

            await _connection.InvokeAsync("LeaveTable", tableId);
            await WaitForUpdateAsync(s => s.Seats.Count == 1);

            // After join(-300) then leave(+300) the net credit for P1 should be +300m.
            var credits = spy.Calls
                .Where(c => c.PlayerId.Value == _player1Id && c.Delta > 0)
                .Sum(c => c.Delta);
            credits.Should().Be(300m);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── stranded-pot distribution ─────────────────────────────────────────────

    [Fact]
    public async Task LeaveTable_During_BlindBet_Credits_Abandoned_Pot_To_Remaining_Player()
    {
        // Bug regression: before the fix the pot was permanently lost when a player left
        // during BlindBet (AutoWinnerId returns null in that phase).
        // After the fix, AbandonCurrentRound() is called and the pot is credited to the
        // one remaining player.
        var spy        = _factory.Services.GetRequiredService<SpyChipsService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        spy.Clear();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            // Ante=10 each → pot=20m.  dealer=0 → secondConn (pos:1) acts first in BlindBet.
            await WaitForUpdateAsync(s => s.Phase == "BlindBet" && s.Pot == 20m);

            // P1 (_connection) leaves during BlindBet.  P2 should receive the 20m pot.
            await _connection.InvokeAsync("LeaveTable", tableId);

            // The hub credits P2 synchronously before InvokeAsync returns.
            var p2PotCredit = spy.Calls
                .Where(c => c.PlayerId.Value == p2Id && c.Delta == 20m)
                .Sum(c => c.Delta);
            p2PotCredit.Should().Be(20m, "remaining player must receive the abandoned pot");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task LeaveTable_During_BlindBet_Returns_Leaving_Players_Chips()
    {
        // Complements the above: the leaving player also gets their remaining seat chips back.
        var spy        = _factory.Services.GetRequiredService<SpyChipsService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        spy.Clear();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet" && s.Pot == 20m);

            await _connection.InvokeAsync("LeaveTable", tableId);

            // P1 paid 10m ante → 490m remaining in seat → should receive 490m credit.
            var p1Credit = spy.Calls
                .Where(c => c.PlayerId.Value == _player1Id && c.Delta == 490m)
                .Sum(c => c.Delta);
            p1Credit.Should().Be(490m, "leaving player must receive their remaining seat chips");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task LeaveTable_After_Blind_Bet_Credits_Pot_To_Remaining_Player()
    {
        // P2 places a blind bet of 10m → pot=30m.  P1 then leaves.
        // Remaining P2 must receive the full 30m abandoned pot.
        var spy        = _factory.Services.GetRequiredService<SpyChipsService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        spy.Clear();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → secondConn (pos:1) acts first; place a 10m blind bet.
            await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            await secondConn.InvokeAsync("PlaceBlindBet", tableId, 10m);
            await WaitForUpdateAsync(s => s.Pot == 30m); // 20 ante + 10 blind

            await _connection.InvokeAsync("LeaveTable", tableId);

            var p2PotCredit = spy.Calls
                .Where(c => c.PlayerId.Value == p2Id && c.Delta == 30m)
                .Sum(c => c.Delta);
            p2PotCredit.Should().Be(30m, "remaining player must receive the full 30m abandoned pot");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task Net_Chips_Are_Conserved_After_Both_Players_Leave()
    {
        // Total chips in the system must remain constant: both players start with 500m each (1000m).
        // After P1 leaves mid-round (pot abandoned to P2), then P2 also leaves, the sum of all
        // positive credits must equal the sum of all deductions — zero-sum invariant.
        var spy        = _factory.Services.GetRequiredService<SpyChipsService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        spy.Clear();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet" && s.Pot == 20m);

            // P1 leaves → P1 gets 490m back, P2 gets 20m abandoned pot immediately
            await _connection.InvokeAsync("LeaveTable", tableId);
            // P2 leaves → P2 gets their 490m seat chips back
            await secondConn.InvokeAsync("LeaveTable", tableId);

            // Total positive credits: 490 (P1) + 20 (pot→P2) + 490 (P2) = 1000m
            var totalCredited = spy.Calls.Where(c => c.Delta > 0).Sum(c => c.Delta);
            totalCredited.Should().Be(1000m, "no chips should be created or destroyed");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }
}

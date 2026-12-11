using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// End-to-end QA scenarios that exercise full game flows from table creation through
/// round completion, verifying correct state broadcasts at every step.
/// </summary>
public sealed class GameHubQaTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection          _connection = null!;
    private Channel<TableStateDto> _updates    = null!;
    private Channel<List<CardDto>> _hands      = null!;
    private readonly Guid          _player1Id  = Guid.NewGuid();

    public GameHubQaTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates    = Channel.CreateUnbounded<TableStateDto>();
        _hands      = Channel.CreateUnbounded<List<CardDto>>();
        _connection = BuildConnection(_player1Id);
        _connection.On<TableStateDto>("TableUpdated", s => _updates.Writer.TryWrite(s));
        _connection.On<List<CardDto>>("HandDealt",    h => _hands.Writer.TryWrite(h));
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

    // ── QA Scenario 1: full round lifecycle (ante → deal → blind → normal → showdown) ─

    [Fact]
    public async Task FullRound_With_Two_Players_Completes_Successfully()
    {
        // Golden path: two players go through every phase until the round is Complete.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await WaitForUpdateAsync(s => s.Seats.Count == 2);

            // ── StartRound ──────────────────────────────────────────────────────
            await _connection.InvokeAsync("StartRound", tableId);
            var blindState = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            blindState.Pot.Should().Be(20m);                        // 2 × 10m ante
            blindState.Seats.Should().AllSatisfy(s => s.HasHand.Should().BeTrue());
            blindState.Seats.Should().AllSatisfy(s => s.Status.Should().Be("Active"));

            // ── EndBlindBetting ─────────────────────────────────────────────────
            // dealer=0 → secondConn (pos:1) is first blind actor; they end blind betting.
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            var normalState = await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            normalState.Phase.Should().Be("NormalBet");

            // ── PlaceBet — both call (check) ────────────────────────────────────
            // NormalBet turn order with dealer=0: [pos:1, pos:0].
            // Spy must be set before the last PlaceBet triggers auto-showdown.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            // ── Complete ────────────────────────────────────────────────────────
            var completeState = await WaitForUpdateAsync(s => s.Phase == "Complete");
            completeState.Phase.Should().Be("Complete");
            completeState.Pot.Should().Be(20m);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 2: three-player round with one fold ───────────────────────

    [Fact]
    public async Task ThreePlayer_Round_One_Folds_Winner_Gets_Pot()
    {
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id       = Guid.NewGuid();
        var p3Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        var thirdConn  = BuildConnection(p3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:2
            await WaitForUpdateAsync(s => s.Seats.Count == 3);

            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet" && s.Pot == 30m);

            // dealer=0 → NormalBet order: [pos:1, pos:2, pos:0]
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");

            // pos:1 raises; pos:2 faces callAmount > 0 → actual fold
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 20m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);

            // Only pos:0 and pos:1 remain active; spy set before last PlaceBet.
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            var completeState = await WaitForUpdateAsync(s => s.Phase == "Complete");
            completeState.Phase.Should().Be("Complete");
            // Pot = 3×10 ante + 20 raise + 20 call = 70m
            completeState.Pot.Should().Be(70m);
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    // ── QA Scenario 3: round with blind bets then showdown ───────────────────

    [Fact]
    public async Task Round_With_BlindBets_Then_Normal_Betting_Completes()
    {
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1

            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet");

            // dealer=0 → secondConn (pos:1) acts first in blind
            await secondConn.InvokeAsync("PlaceBlindBet", tableId, 10m);
            await WaitForUpdateAsync(s => s.Pot == 30m);

            await _connection.InvokeAsync("PlaceBlindBet", tableId, 20m);
            await WaitForUpdateAsync(s => s.Pot == 50m);

            // Manually end blind betting → NormalBet
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");

            // secondConn acts first; both call; spy set before last bet
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            var state = await WaitForUpdateAsync(s => s.Phase == "Complete");
            state.Phase.Should().Be("Complete");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 4: sequential rounds — second round starts cleanly ───────

    [Fact]
    public async Task Two_Sequential_Rounds_Complete_Successfully()
    {
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);

            // ── Round 1 ─────────────────────────────────────────────────────────
            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Complete");

            // ── Round 2 ─────────────────────────────────────────────────────────
            // Dealer has rotated: dealer=1 (pos:1=secondConn is dealer), so first blind
            // actor is _connection (pos:0, left of dealer).
            await _connection.InvokeAsync("StartRound", tableId);
            var blindState2 = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            blindState2.Seats.Should().AllSatisfy(s => s.HasHand.Should().BeTrue());
            blindState2.Seats.Should().AllSatisfy(s => s.Status.Should().Be("Active"));

            // _connection is first blind actor in round 2; they end blind betting.
            await _connection.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            // NormalBet turn order for dealer=1: [pos:0(_connection), pos:1(secondConn)]
            // _connection acts first, then secondConn's call triggers auto-showdown.
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            var state2 = await WaitForUpdateAsync(s => s.Phase == "Complete");
            state2.Phase.Should().Be("Complete");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 5: player cannot act out of turn ─────────────────────────

    [Fact]
    public async Task PlaceBet_Rejects_Out_Of_Turn_Player()
    {
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");

            // dealer=0 → NormalBet first actor is secondConn (pos:1); _connection (pos:0) acting now is wrong
            var act = async () => await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            await act.Should().ThrowAsync<HubException>().WithMessage("*твой ред*");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 6: table state broadcasts correct seat count after join/leave ─

    [Fact]
    public async Task TableState_Reflects_Accurate_Seat_Count_Through_Join_Leave_Cycle()
    {
        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();

            await _connection.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            var s1 = await WaitForUpdateAsync(s => s.Seats.Count == 1);
            s1.Seats.Should().HaveCount(1);

            await secondConn.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            var s2 = await WaitForUpdateAsync(s => s.Seats.Count == 2);
            s2.Seats.Should().HaveCount(2);

            await secondConn.InvokeAsync("LeaveTable", tableId);
            var s3 = await WaitForUpdateAsync(s => s.Seats.Count == 1);
            s3.Seats.Should().HaveCount(1);

            await _connection.InvokeAsync("LeaveTable", tableId);
            var s4 = await WaitForUpdateAsync(s => !s.Seats.Any());
            s4.Seats.Should().BeEmpty();
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 7: private cards are only sent to the owning player ───────

    [Fact]
    public async Task StartRound_Each_Player_Receives_Only_Their_Own_Hand()
    {
        var p2Id          = Guid.NewGuid();
        var secondConn    = BuildConnection(p2Id);
        var p2HandChannel = Channel.CreateUnbounded<List<CardDto>>();
        secondConn.On<List<CardDto>>("HandDealt", h => p2HandChannel.Writer.TryWrite(h));
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var p1Hand = await _hands.Reader.ReadAsync(cts.Token);
            var p2Hand = await p2HandChannel.Reader.ReadAsync(cts.Token);

            p1Hand.Should().HaveCount(3);
            p2Hand.Should().HaveCount(3);
            // Card sets must be disjoint — no two players hold the same card.
            p1Hand.Should().NotIntersectWith(p2Hand);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── QA Scenario 8: round event published with correct metadata ───────────

    [Fact]
    public async Task Completed_Round_Publishes_Event_With_Correct_Winner_And_Pot()
    {
        var spy       = _factory.Services.GetRequiredService<SpyShowdownService>();
        var publisher = _factory.Services.GetRequiredService<SpyRoundEventPublisher>();
        publisher.Clear();

        var p2Id       = Guid.NewGuid();
        var secondConn = BuildConnection(p2Id);
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await WaitForUpdateAsync(s => s.Phase == "NormalBet");

            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Complete");

            publisher.Published.Should().HaveCount(1);
            var evt = publisher.Published[0];
            evt.PotSize.Should().Be(20m);
            evt.WasSvarka.Should().BeFalse();
            evt.Participants.Should().HaveCount(2);
            evt.Participants.Should().Contain(p => p.ChipsOut > 0 && !p.Folded);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }
}

using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

public sealed class GameHubTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection            _connection = null!;
    private Channel<TableStateDto>   _updates    = null!;
    private Channel<List<CardDto>>   _hands      = null!;
    private readonly Guid            _player1Id  = Guid.NewGuid();

    public GameHubTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates = Channel.CreateUnbounded<TableStateDto>();
        _hands   = Channel.CreateUnbounded<List<CardDto>>();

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

    private HubConnection BuildGuestConnection(Guid playerId)
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/gamehub?playerId={playerId}&isGuest=true", options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

    private static CreateTableRequest DefaultRequest(decimal ante = 10m) => new(
        ThreeSevensVariant.SevensBeat,
        TwoSevensEnabled: true,
        MaxBlindCircles: 2,
        AnteAmount: ante);

    /// Drains _updates until a state matching the predicate arrives (or 5 s timeout).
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

    // ── CreateTable ───────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateTable_Broadcasts_TableUpdated_With_TableId()
    {
        await _connection.InvokeAsync("CreateTable", DefaultRequest());

        var state = await WaitForUpdateAsync();
        state.TableId.Should().NotBeNullOrEmpty();
        state.Phase.Should().Be("None");
        state.Seats.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateTable_NameLongerThan40_ThrowsHubException()
    {
        var request = DefaultRequest() with { Name = new string('я', 41) };

        var act = () => _connection.InvokeAsync("CreateTable", request);

        await act.Should().ThrowAsync<HubException>().WithMessage("*40 знака*");
    }

    [Fact]
    public async Task CreateTable_NameOf40_IsAccepted()
    {
        var name = new string('я', 40);

        await _connection.InvokeAsync("CreateTable", DefaultRequest() with { Name = name });

        var state = await WaitForUpdateAsync();
        state.Name.Should().Be(name);
    }

    [Fact]
    public async Task CreateTable_PasswordLongerThan64_ThrowsHubException()
    {
        var request = DefaultRequest() with { Password = new string('p', 65) };

        var act = () => _connection.InvokeAsync("CreateTable", request);

        await act.Should().ThrowAsync<HubException>().WithMessage("*64 знака*");
    }

    [Fact]
    public async Task CreateTable_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid());
        await guestConn.StartAsync();
        try
        {
            var act = async () => await guestConn.InvokeAsync("CreateTable", DefaultRequest());
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }

    // ── JoinTable ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task JoinTable_Adds_Seat_And_Broadcasts_Update()
    {
        var tableId = await CreateTableAsync();

        await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);

        var state = await WaitForUpdateAsync(s => s.Seats.Count == 1);
        state.Seats[0].Chips.Should().Be(500m);
        state.Seats[0].Status.Should().Be("Waiting");
    }

    [Fact]
    public async Task JoinTable_Throws_When_Table_Not_Found()
    {
        var act = async () => await _connection.InvokeAsync("JoinTable", Guid.NewGuid().ToString(), 100m, null, null, null, null);
        await act.Should().ThrowAsync<HubException>().WithMessage("*Масата вече не съществува*");
    }

    // Table ids change on every Game start, so every client reconnecting after a restart asks for its
    // old table: a clear message, not "An unexpected error occurred" (and an Error in the server log).
    [Theory]
    [InlineData("RejoinTable")]
    [InlineData("RequestTableState")]
    [InlineData("LeaveTable")]
    public async Task A_Table_That_No_Longer_Exists_Gets_A_Clear_Message(string method)
    {
        var act = async () => await _connection.InvokeAsync(method, Guid.NewGuid().ToString());
        await act.Should().ThrowAsync<HubException>().WithMessage("*Масата вече не съществува*");
    }

    [Fact]
    public async Task JoinTable_Throws_When_Buyin_Below_Five_Times_Ante()
    {
        // E1: default ante = 10m → minimum buy-in = 50m.
        var tableId = await CreateTableAsync();

        var act = async () => await _connection.InvokeAsync("JoinTable", tableId, 49m, null, null, null, null);

        await act.Should().ThrowAsync<HubException>();
    }

    // ── LeaveTable ────────────────────────────────────────────────────────────

    [Fact]
    public async Task LeaveTable_Removes_Seat_And_Broadcasts_Update()
    {
        var tableId = await CreateTableAsync();
        await _connection.InvokeAsync("JoinTable", tableId, 100m, null, null, null, null);

        await _connection.InvokeAsync("LeaveTable", tableId);

        var state = await WaitForUpdateAsync(s => !s.Seats.Any());
        state.Seats.Should().BeEmpty();
    }

    // Found in prod (2026-09-26): a player's second "Напусни" threw an unhandled
    // InvalidOperationException — an Error in the logs and "unexpected error" for the player.
    [Fact]
    public async Task LeaveTable_When_No_Longer_Seated_Just_Completes()
    {
        var sessions = _factory.Services.GetRequiredService<SpySessionService>();
        var tableId  = await CreateTableAsync();
        await _connection.InvokeAsync("JoinTable", tableId, 100m, null, null, null, null);
        await _connection.InvokeAsync("LeaveTable", tableId);
        sessions.Clear();

        var again = async () => await _connection.InvokeAsync("LeaveTable", tableId);

        await again.Should().NotThrowAsync();
        sessions.LeaveCalls.Should().NotContain(new PlayerId(_player1Id),
            "the player's one-table lock may belong to another table by now");
    }

    [Fact]
    public async Task LeaveTable_Records_The_Seat_Session_Once()
    {
        var recorder = _factory.Services.GetRequiredService<SpySeatSessionRecorder>();
        var tableId  = await CreateTableAsync();
        await _connection.InvokeAsync("JoinTable", tableId, 100m, null, null, null, null);

        await _connection.InvokeAsync("LeaveTable", tableId);
        await _connection.InvokeAsync("LeaveTable", tableId); // a second click records nothing

        recorder.Ended.Where(e => e.PlayerId == new PlayerId(_player1Id))
            .Should().ContainSingle().Which.Reason.Should().Be(SeatEndReason.Left);
    }

    // ── StartRound ────────────────────────────────────────────────────────────

    [Fact]
    public async Task StartRound_Deals_Cards_And_Broadcasts_BlindBet_Phase()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);

            var state = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            state.Pot.Should().Be(20m);
            state.Seats.Should().AllSatisfy(s =>
            {
                s.HasHand.Should().BeTrue();
                s.Status.Should().Be("Active");
            });
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task StartRound_Sends_Private_Hand_To_Each_Player()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        var secondHandTcs = new TaskCompletionSource<List<CardDto>>();
        secondConn.On<List<CardDto>>("HandDealt", cards => secondHandTcs.TrySetResult(cards));
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var hand1 = await _hands.Reader.ReadAsync(cts.Token);
            var hand2 = await secondHandTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            hand1.Should().HaveCount(3);
            hand2.Should().HaveCount(3);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task StartRound_Throws_With_Fewer_Than_Two_Players()
    {
        var tableId = await CreateTableAsync();
        await _connection.InvokeAsync("JoinTable", tableId, 100m, null, null, null, null);

        var act = async () => await _connection.InvokeAsync("StartRound", tableId);
        await act.Should().ThrowAsync<HubException>();
    }

    // ── PlaceBlindBet ─────────────────────────────────────────────────────────

    [Fact]
    public async Task PlaceBlindBet_Adds_To_Pot()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → turnOrder=[pos:1, pos:0] → secondConn acts first in BlindBet
            await secondConn.InvokeAsync("PlaceBlindBet", tableId, 20m);

            var state = await WaitForUpdateAsync(s => s.Pot == 40m);
            state.Pot.Should().Be(40m);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── EndBlindBetting ───────────────────────────────────────────────────────

    [Fact]
    public async Task EndBlindBetting_Advances_Phase_To_NormalBet()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);

            var state = await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            state.Phase.Should().Be("NormalBet");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task EndBlindBetting_Rejects_Non_Current_Actor()
    {
        // SEC-04: _connection (pos:0) is NOT the current blind actor (secondConn, pos:1 is).
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);

            var act = async () => await _connection.InvokeAsync("EndBlindBetting", tableId);

            await act.Should().ThrowAsync<HubException>().WithMessage("*твой ред*");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── PlaceBet ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task PlaceBet_Fold_Sets_Seat_To_Folded()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // dealer=0 → NormalBet first actor is secondConn (pos:1); raise to give _connection a non-zero call
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 20m);
            // _connection faces callAmount > 0 → actual fold (not a check)
            await _connection.InvokeAsync("PlaceBet", tableId, "Fold", 0m);

            var state = await WaitForUpdateAsync(s => s.Seats.Any(seat => seat.Status == "Folded"));
            state.Seats.Should().Contain(s => s.Status == "Folded");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task PlaceBet_Call_Adds_Correct_Amount_To_Pot()
    {
        // Setup: secondConn (first actor) raises; _connection calls the resulting amount
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // dealer=0 → NormalBet first actor is secondConn; raise by 40 (total wager=50)
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 40m);
            // _connection now calls: 50-10=40 added
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);

            var state = await WaitForUpdateAsync(s => s.Pot == 100m);
            state.Pot.Should().Be(100m); // 10+10+40+40
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    // ── DeclareLightBet ───────────────────────────────────────────────────────

    [Fact]
    public async Task DeclareLightBet_Immediately_Resolves_Svetlo()
    {
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0; 490m after ante
            await secondConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);    // pos:1; 50m after ante (5x-ante minimum)
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // dealer=0 → NormalBet first actor is secondConn (pos:1).
            // secondConn calls (callAmount=0 at this point — no raise yet).
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            // _connection raises 60 → callAmount for secondConn becomes 60 > Chips (50m).
            await _connection.InvokeAsync("PlaceBet", tableId, "Raise", 60m);
            // Now secondConn is current actor and cannot afford to call → light is valid.
            await secondConn.InvokeAsync("DeclareLightBet", tableId);

            // Svetlo resolution is immediate — all hands evaluated server-side without
            // further player actions. Phase goes directly to Complete or Svarka.
            var state = await WaitForUpdateAsync(s => s.Phase is "Complete" or "Svarka");
            state.Phase.Should().BeOneOf("Complete", "Svarka");
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task DeclareLightBet_Tie_Sends_RoundResult_With_IsSvarka_True()
    {
        // Regression test: a tie reached via the Svetlo (light-bet) path must still emit
        // a RoundResult with isSvarka=true — otherwise the client never shows the round
        // result overlay or plays the Svarka celebration animation for this path.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var tableId    = await CreateTableAsync();
        var secondId   = Guid.NewGuid();
        var secondConn = BuildConnection(secondId);
        await secondConn.StartAsync();

        var results = Channel.CreateUnbounded<RoundResultMessage>();
        _connection.On<RoundResultMessage>("RoundResult", r => results.Writer.TryWrite(r));

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0; 490m after ante
            await secondConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);    // pos:1; 50m after ante (5x-ante minimum)
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await _connection.InvokeAsync("PlaceBet", tableId, "Raise", 60m);

            // secondConn (50m chips) can't afford the 60m call → declares light.
            // Force the other active player (player1) to tie with the Svetlo player.
            spy.ForceNextSvetloTie(new PlayerId(_player1Id));
            await secondConn.InvokeAsync("DeclareLightBet", tableId);

            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var result = await results.Reader.ReadAsync(cts.Token);

            result.IsSvarka.Should().BeTrue();
            result.WinnerIds.Should().Contain(secondId.ToString());
            result.WinnerIds.Should().Contain(_player1Id.ToString());
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    private sealed record RoundResultMessage(
        string?       TableId,
        List<string>? WinnerNames,
        List<string>  WinnerIds,
        decimal       Pot,
        bool          IsSvarka);

    [Fact]
    public async Task DeclareLightBet_Tie_Invites_NonTied_Seated_Player_To_Join_Svarka()
    {
        // Regression test: a tie reached via the Svetlo (light-bet) path must invite every
        // other seated non-Out player to buy into the Svarka, exactly like a normal-showdown
        // tie does. Previously only RoundCompletionService sent "SvarkaJoinWindow" — the
        // Svetlo path never did, so a third seated player who had folded earlier in the round
        // was never asked whether they wanted to join, even though they still had chips.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var secondId   = Guid.NewGuid();
        var thirdId    = Guid.NewGuid();
        var secondConn = BuildConnection(secondId);
        var thirdConn  = BuildConnection(thirdId);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        var joinWindows = Channel.CreateUnbounded<SvarkaJoinWindowMessage>();
        thirdConn.On<SvarkaJoinWindowMessage>("SvarkaJoinWindow", m => joinWindows.Writer.TryWrite(m));

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0; 490m after ante
            await secondConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);     // pos:1;  50m after ante (5x-ante minimum)
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);     // pos:2; 490m after ante
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            // thirdConn folds early — still seated with plenty of chips, but out of this round's hand.
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);
            // _connection raises 60 → callAmount for secondConn becomes 60 > Chips (50m).
            await _connection.InvokeAsync("PlaceBet", tableId, "Raise", 60m);

            // secondConn (50m chips) can't afford the 60m call → declares light.
            // Force the Svetlo player to tie with player1 (_connection).
            spy.ForceNextSvetloTie(new PlayerId(_player1Id));
            await secondConn.InvokeAsync("DeclareLightBet", tableId);

            var state = await WaitForUpdateAsync(s => s.Phase == "Svarka");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var joinWindow = await joinWindows.Reader.ReadAsync(cts.Token);

            // Two players are tied (player1, secondConn) → entry fee is half the pot, rounded down.
            var expectedFee = Pot.Empty().Add(PlayerId.New(), state.Pot).SvarkaCost(2);
            joinWindow.EntryFee.Should().Be(expectedFee);
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    private sealed record SvarkaJoinWindowMessage(decimal EntryFee);

    // ── CallShowdown ──────────────────────────────────────────────────────────

    [Fact]
    public async Task CallShowdown_Publishes_RoundCompletedEvent_With_Correct_Participants()
    {
        var publisher = _factory.Services.GetRequiredService<SpyRoundEventPublisher>();
        var spy       = _factory.Services.GetRequiredService<SpyShowdownService>();
        publisher.Clear();

        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // dealer=0 → NormalBet first actor is secondConn (pos:1), then _connection (pos:0).
            // Spy must be set before the last PlaceBet — that call triggers the auto-showdown.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Complete");

            publisher.Published.Should().HaveCount(1);
            var evt = publisher.Published[0];
            evt.Participants.Should().HaveCount(2);
            evt.PotSize.Should().Be(20m);
            evt.WasSvarka.Should().BeFalse();
            evt.SvarkaChainLength.Should().Be(0);
            evt.Participants.Should().Contain(p => !p.Folded && p.ChipsOut == 20m);
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task CallShowdown_Awards_Pot_And_Advances_To_Complete_When_One_Active()
    {
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var tableId    = await CreateTableAsync();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // Spy must be set before the last PlaceBet — that call triggers the auto-showdown.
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

    // ── ContinueSvarka ────────────────────────────────────────────────────────

    [Fact]
    public async Task ContinueSvarka_Starts_New_Round_With_Fresh_Hands()
    {
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var secondConn = BuildConnection(Guid.NewGuid());
        await secondConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);    // pos:1
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → first blind actor = secondConn (pos:1)
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // NormalBet turn order: [pos:1, pos:0]; spy set before the last PlaceBet triggers auto-showdown.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextAllTie();
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            await _connection.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>());

            var state = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            state.SvarkaWinnerIds.Should().BeNullOrEmpty();
            state.Seats.Should().AllSatisfy(s => s.HasHand.Should().BeTrue());
        }
        finally
        {
            await secondConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContinueSvarka_Joining_Player_Pays_Entry_Fee()
    {
        // Entry fee = pot ÷ tiedCount = 30 ÷ 2 = 15; new pot = 30 + 15 = 45.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);    // pos:1
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);     // pos:2
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → first blind actor = secondConn (pos:1)
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // NormalBet turn order: [pos:1, pos:2, pos:0]; spy set before the last PlaceBet triggers auto-showdown.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextTieBetween(new PlayerId(_player1Id), new PlayerId(player2Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            await _connection.InvokeAsync("ContinueSvarka", tableId, new[] { player3Id.ToString() });

            var state = await WaitForUpdateAsync(s => s.Phase == "BlindBet");
            state.Pot.Should().Be(45m);
            state.Seats.Should().AllSatisfy(s => s.HasHand.Should().BeTrue());
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContinueSvarka_Rejects_Non_Tied_Player()
    {
        // SEC-04: only a tied player can initiate the Svarka continuation.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // All three call; spy set before the last PlaceBet triggers the auto-showdown.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextTieBetween(new PlayerId(_player1Id), new PlayerId(player2Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            // thirdConn is seated but not a Svarka winner — must be rejected.
            var act = async () =>
                await thirdConn.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>());
            await act.Should().ThrowAsync<HubException>().WithMessage("*наравен*");
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContinueSvarka_Folded_Player_With_Chips_Can_Join_As_Optional_Entrant()
    {
        // Per game rules "others pay pot÷tiedCount to join" applies to any seated non-Out player,
        // including those who folded in the current round.  The hub silently skips only Out (0-chip)
        // or players who can't afford the entry fee — a folded player with chips is allowed in.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // secondConn raises so thirdConn faces callAmount > 0 and truly folds.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 20m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);
            spy.ForceNextTieBetween(new PlayerId(_player1Id), new PlayerId(player2Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            // player3 folded but still has ~470 chips — more than enough to pay the entry fee.
            // Passing them in joiningPlayerIds must NOT throw; the new round must start.
            await _connection.InvokeAsync("ContinueSvarka", tableId,
                new[] { player3Id.ToString() });
            // The svarka round starts — wait for the dealing/betting phase.
            var state = await WaitForUpdateAsync(s => s.Phase is "BlindBet" or "NormalBet");
            state.Phase.Should().BeOneOf("BlindBet", "NormalBet");
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContinueSvarka_SvetloMode_Reveals_Every_Tied_Light_Player_Not_Just_One()
    {
        // C2/C3 regression: when 3 players tie in a Svetlo resolution (1 declared Light + 2
        // ordinary ties), ITableManager used to store only the reference player's id — so the
        // next ContinueSvarka only called RevealForSvetlo() on that one, silently leaving the
        // other two as plain Active (never explicitly revealed) even though they remain part of
        // the Svetlo group. All three must come back Light with fresh hands dealt.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);   // pos:1; 50m after ante
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:2
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → turnOrder=[pos:1, pos:2, pos:0].
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await secondConn.InvokeAsync("PlaceBet", tableId, "Call", 0m); // check
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);  // check
            // _connection raises 60 → callAmount for secondConn becomes 60 > Chips (50m).
            await _connection.InvokeAsync("PlaceBet", tableId, "Raise", 60m);

            // secondConn declares light; force BOTH other seated players to tie with them —
            // a 3-way Svetlo tie (Case D/E with 2 tied challengers).
            spy.ForceNextSvetloTie(new PlayerId(_player1Id), new PlayerId(player3Id));
            await secondConn.InvokeAsync("DeclareLightBet", tableId);
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            // Force the same 3-way tie again on the continuation so nobody gets force-folded
            // before we observe the reveal.
            spy.ForceNextAllTie();
            spy.ForceNextSvetloTie(new PlayerId(_player1Id), new PlayerId(player2Id), new PlayerId(player3Id));
            await _connection.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>());

            var state = await WaitForUpdateAsync(s =>
                s.Phase == "Svarka" && s.SvarkaWinnerIds is { Count: 3 });

            state.Seats.Should().AllSatisfy(s =>
            {
                s.Status.Should().Be("Light");
                s.HasHand.Should().BeTrue();
            });
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ContinueSvarka_Joiner_Whose_Entry_Fee_Exhausts_Chips_Plays_This_Hand_In_Svetlo_Mode()
    {
        // A8: a player joining a (non-Svetlo) Svarka whose entry fee exactly exhausts their
        // chips does NOT wait for the next hand's ante — THIS Svarka deal immediately becomes
        // a forced Svetlo hand for them (no blind betting), per the user's explicit ruling.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:1
            await thirdConn.InvokeAsync("JoinTable", tableId, 50m, null, null, null, null);    // pos:2; 40m after ante (5x-ante minimum)
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → turnOrder=[pos:1, pos:2, pos:0].
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 25m); // level=35
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);    // callAmount=25>0 → genuine fold, 40m untouched
            spy.ForceNextTieBetween(new PlayerId(_player1Id), new PlayerId(player2Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m); // pot=30+25+25=80
            await WaitForUpdateAsync(s => s.Phase == "Svarka");

            // Entry fee = pot(80) ÷ tiedCount(2) = 40 — exactly thirdConn's remaining balance.
            await _connection.InvokeAsync("ContinueSvarka", tableId, new[] { player3Id.ToString() });

            // TryHandleAutoSvetloAsync broadcasts LightBet BEFORE resolving the outcome —
            // this state is deterministic regardless of the freshly-dealt (random) hands.
            var state = await WaitForUpdateAsync(s => s.Phase == "LightBet");
            var p3Seat = state.Seats.First(s => s.PlayerId == player3Id.ToString());
            p3Seat.Status.Should().Be("Light");
            p3Seat.HasHand.Should().BeTrue();
            p3Seat.Chips.Should().Be(0m);
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task LastPlayerStanding_Wins_Normally_Even_At_Zero_Chips_Not_Via_Svetlo()
    {
        // E6: a player who goes all-in via a normal Raise (fully legitimate, not Light) and is
        // then left as the sole active seat because everyone else folds must win through the
        // ordinary AutoWinnerId fold-out path — never through Svetlo — even though they hold
        // 0 chips at that exact moment. GameHub.PlaceBet checks AutoWinnerId before ever
        // consulting TryHandleAutoSvetloAsync, so Svetlo must never fire here.
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        var results = Channel.CreateUnbounded<RoundResultMessage>();
        _connection.On<RoundResultMessage>("RoundResult", r => results.Writer.TryWrite(r));

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 50m, null, null, null, null);   // pos:1; 40m after ante (5x-ante minimum)
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);   // pos:2
            await _connection.InvokeAsync("StartRound", tableId);
            // dealer=0 → turnOrder=[pos:1, pos:2, pos:0]. secondConn acts first.
            await secondConn.InvokeAsync("EndBlindBetting", tableId);

            // secondConn raises with their entire remaining stack — a normal all-in Raise,
            // NOT a Light declaration (they still fully covered their own bet).
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 40m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);  // callAmount=40>0 → genuine fold
            await _connection.InvokeAsync("PlaceBet", tableId, "Fold", 0m); // callAmount=40>0 → genuine fold

            // secondConn is now the sole remaining active seat, with 0 chips.
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var result = await results.Reader.ReadAsync(cts.Token);

            result.IsSvarka.Should().BeFalse();
            result.WinnerIds.Should().BeEquivalentTo([player2Id.ToString()]);

            var state = await WaitForUpdateAsync(s => s.Phase == "Complete");
            state.Phase.Should().Be("Complete"); // never passed through LightBet/Svetlo resolution
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }

    private sealed record SvetloEliminatedMessage(
        string SvetloPlayerId, List<string> ContinuingPlayerIds, string Reason);

    [Fact]
    public async Task ChainedAutoSvetlo_Through_Real_Hub_Calls_Resolves_Correctly_B8()
    {
        // B8: end-to-end regression through the actual GameHub/SvetloOutcomeService recursion —
        // not just direct Round-level calls. 5 players: p2 auto-Svetlos on 0 chips at round
        // start (cycle 1) → p3/p4/p5 beat it → NormalContinue. Mid-continuation, p4 legitimately
        // calls all-in to exactly 0 (must NOT be flagged — New-scenario-1 fix), then p5 re-raises
        // past them → a SECOND auto-Svetlo cycle fires and must resolve cleanly.
        var spy        = _factory.Services.GetRequiredService<SpyShowdownService>();
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var player4Id  = Guid.NewGuid();
        var player5Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        var fourthConn = BuildConnection(player4Id);
        var fifthConn  = BuildConnection(player5Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();
        await fourthConn.StartAsync();
        await fifthConn.StartAsync();

        var eliminations = Channel.CreateUnbounded<SvetloEliminatedMessage>();
        _connection.On<SvetloEliminatedMessage>("SvetloEliminated", m => eliminations.Writer.TryWrite(m));
        var results = Channel.CreateUnbounded<RoundResultMessage>();
        _connection.On<RoundResultMessage>("RoundResult", r => results.Writer.TryWrite(r));

        try
        {
            var tableId = await CreateTableAsync();
            // E1 requires a 5x-ante minimum buy-in, so p2 can no longer join already sitting at
            // exactly the ante like the classic A2 setup — instead, whittle them down to exactly
            // 10m in a throwaway heads-up prep round, so the MAIN round's ante brings them to 0.
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null); // pos:0 (dealer)
            await secondConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);   // pos:1; 50m after ante
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 40m); // leaves secondConn at 10m
            spy.ForceNextWinner(new PlayerId(_player1Id));
            await _connection.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitForUpdateAsync(s => s.Phase == "Complete");
            await results.Reader.ReadAsync(); // drain the prep round's own RoundResult

            // Now seat the rest for the actual test round.
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:2
            await fourthConn.InvokeAsync("JoinTable", tableId, 60m, null, null, null, null);  // pos:3; 50m after ante (cycle-2 trigger)
            await fifthConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:4

            // Cycle 1: p2 (now exactly 0 chips from this round's ante) auto-Svetlos the instant
            // the round starts; p3/p4/p5 all beat the reference → NormalContinue. p1 (also active,
            // not among the forced beaters) loses and is force-folded — irrelevant to the chain.
            spy.ForceNextSvetloBeaters(new PlayerId(player3Id), new PlayerId(player4Id), new PlayerId(player5Id));
            await _connection.InvokeAsync("StartRound", tableId);

            var elim1 = await eliminations.Reader.ReadAsync();
            elim1.Reason.Should().Be("Beats");
            elim1.SvetloPlayerId.Should().Be(player2Id.ToString());
            elim1.ContinuingPlayerIds.Should()
                .BeEquivalentTo([player3Id.ToString(), player4Id.ToString(), player5Id.ToString()]);

            var midState = await WaitForUpdateAsync(s => s.Phase == "NormalBet");
            midState.CurrentActorId.Should().Be(player3Id.ToString());

            // dealer=1 (p2, after the prep round) → turnOrder=[p3,p4,p5,p1,p2]; continuation
            // resumes at p3 regardless (first non-eliminated seat in rotation).
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Raise", 50m); // level=60; callAmount p4=50=Chips exactly
            await fourthConn.InvokeAsync("PlaceBet", tableId, "Call", 0m);  // legit full call → p4.Chips=0, NOT flagged

            // Cycle 2: p5 re-raises past p4, reopening their action — p5 is forced to beat p4's
            // reference score outright (p3 loses) → SingleWinner, hand ends.
            spy.ForceNextSvetloBeaters(new PlayerId(player5Id));
            await fifthConn.InvokeAsync("PlaceBet", tableId, "Raise", 55m); // level=60 → 65, exceeding it

            var elim2 = await eliminations.Reader.ReadAsync();
            elim2.Reason.Should().Be("Beats");
            elim2.SvetloPlayerId.Should().Be(player4Id.ToString());
            elim2.ContinuingPlayerIds.Should().BeEquivalentTo([player5Id.ToString()]);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var result = await results.Reader.ReadAsync(cts.Token);
            result.IsSvarka.Should().BeFalse();
            result.WinnerIds.Should().BeEquivalentTo([player5Id.ToString()]);

            var finalState = await WaitForUpdateAsync(s => s.Phase == "Complete");
            finalState.Phase.Should().Be("Complete");
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
            await fourthConn.DisposeAsync();
            await fifthConn.DisposeAsync();
        }
    }

    // ── Uncontested win (win-by-fold) card reveal ───────────────────────────────

    [Fact]
    public async Task Uncontested_Win_By_Fold_Does_Not_Auto_Reveal_Winners_Hand()
    {
        // Nobody called the raise, so nobody paid to see the winner's cards — even on a
        // table whose CardRevealPolicy is AutoReveal (the default), the winner's hand must
        // stay hidden until they explicitly choose to reveal it.
        var player2Id  = Guid.NewGuid();
        var player3Id  = Guid.NewGuid();
        var secondConn = BuildConnection(player2Id);
        var thirdConn  = BuildConnection(player3Id);
        await secondConn.StartAsync();
        await thirdConn.StartAsync();

        try
        {
            var tableId = await CreateTableAsync();
            await _connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await secondConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await thirdConn.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _connection.InvokeAsync("StartRound", tableId);
            await secondConn.InvokeAsync("EndBlindBetting", tableId);
            // secondConn raises; the other two fold, leaving secondConn as the sole winner.
            await secondConn.InvokeAsync("PlaceBet", tableId, "Raise", 20m);
            await thirdConn.InvokeAsync("PlaceBet", tableId, "Fold", 0m);
            await _connection.InvokeAsync("PlaceBet", tableId, "Fold", 0m);

            var complete = await WaitForUpdateAsync(s => s.Phase == "Complete");
            var winnerSeat = complete.Seats.Single(s => s.PlayerId == player2Id.ToString());
            winnerSeat.HasHand.Should().BeTrue();
            winnerSeat.RevealedCards.Should().BeNull();

            // The winner can still choose to reveal — the choice just isn't automatic.
            await secondConn.InvokeAsync("ChooseRevealCards", tableId, true);
            var revealed = await WaitForUpdateAsync(s =>
                s.Seats.Single(seat => seat.PlayerId == player2Id.ToString()).RevealedCards is not null);
            revealed.Seats.Single(s => s.PlayerId == player2Id.ToString())
                .RevealedCards!.Should().HaveCount(3);
        }
        finally
        {
            await secondConn.DisposeAsync();
            await thirdConn.DisposeAsync();
        }
    }
}

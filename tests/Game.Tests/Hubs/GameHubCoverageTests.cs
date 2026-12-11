using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// Integration coverage for the hub methods not exercised by <see cref="GameHubTests"/>:
/// table administration (kick/ban/delete/settings), the start-round vote, direct showdown,
/// card reveal, avatar refresh, reconnect, the Svarka join registration, and the full
/// Кибик (observer) lifecycle. CLAUDE.md requires every hub method to have an integration test.
/// </summary>
public sealed class GameHubCoverageTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection          _admin     = null!;
    private Channel<TableStateDto> _updates   = null!;
    private readonly Guid          _adminId   = Guid.NewGuid();

    public GameHubCoverageTests(TestWebApplicationFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates = Channel.CreateUnbounded<TableStateDto>();
        _admin   = BuildConnection(_adminId);
        _admin.On<TableStateDto>("TableUpdated", s => _updates.Writer.TryWrite(s));
        await _admin.StartAsync();
    }

    public async Task DisposeAsync() => await _admin.DisposeAsync();

    // ── helpers ───────────────────────────────────────────────────────────────

    private HubConnection BuildConnection(Guid playerId)
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/gamehub?playerId={playerId}", options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

    private static CreateTableRequest Request(
        decimal ante = 10m, string? password = null, bool allowKibik = true,
        CardRevealPolicy cardRevealPolicy = CardRevealPolicy.AutoReveal) => new(
        ThreeSevensVariant.SevensBeat,
        TwoSevensEnabled: true,
        MaxBlindCircles: 2,
        AnteAmount: ante,
        Password: password,
        AllowKibik: allowKibik,
        CardRevealPolicy: cardRevealPolicy);

    private async Task<TableStateDto> WaitAsync(
        Channel<TableStateDto> ch, Func<TableStateDto, bool>? predicate = null)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await foreach (var state in ch.Reader.ReadAllAsync(cts.Token))
                if (predicate is null || predicate(state))
                    return state;
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("Timed out waiting for matching TableUpdated.");
        }
        throw new InvalidOperationException("Channel closed without matching state.");
    }

    private Task<TableStateDto> WaitAsync(Func<TableStateDto, bool>? predicate = null)
        => WaitAsync(_updates, predicate);

    private async Task<string> CreatePublicTableAsync(
        bool allowKibik = true, CardRevealPolicy cardRevealPolicy = CardRevealPolicy.AutoReveal)
    {
        await _admin.InvokeAsync("CreateTable", Request(allowKibik: allowKibik, cardRevealPolicy: cardRevealPolicy));
        return (await WaitAsync()).TableId;
    }

    private static Channel<TableStateDto> AttachUpdates(HubConnection conn)
    {
        var ch = Channel.CreateUnbounded<TableStateDto>();
        conn.On<TableStateDto>("TableUpdated", s => ch.Writer.TryWrite(s));
        return ch;
    }

    // ── JoinTableWithPassword ───────────────────────────────────────────────────

    [Fact]
    public async Task JoinTableWithPassword_Correct_Password_Adds_Seat()
    {
        await _admin.InvokeAsync("CreateTable", Request(password: "secret"));
        var tableId = (await WaitAsync()).TableId;

        await _admin.InvokeAsync("JoinTableWithPassword", tableId, 100m, "secret", null, null, null, null);

        var state = await WaitAsync(s => s.Seats.Count == 1);
        state.Seats.Should().HaveCount(1);
        state.HasPassword.Should().BeTrue();
    }

    [Fact]
    public async Task JoinTableWithPassword_Wrong_Password_Throws()
    {
        await _admin.InvokeAsync("CreateTable", Request(password: "secret"));
        var tableId = (await WaitAsync()).TableId;

        var act = async () =>
            await _admin.InvokeAsync("JoinTableWithPassword", tableId, 100m, "wrong", null, null, null, null);
        await act.Should().ThrowAsync<HubException>().WithMessage("*парола*");
    }

    // ── RequestTableState ───────────────────────────────────────────────────────

    [Fact]
    public async Task RequestTableState_Sends_Current_State_To_Caller()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var viewer   = BuildConnection(Guid.NewGuid());
        var viewerCh = AttachUpdates(viewer);
        await viewer.StartAsync();
        try
        {
            await viewer.InvokeAsync("RequestTableState", tableId);
            var state = await WaitAsync(viewerCh, s => s.TableId == tableId);
            state.Seats.Should().HaveCount(1);
        }
        finally { await viewer.DisposeAsync(); }
    }

    // ── UpdateTableSettings ─────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateTableSettings_Admin_Changes_Ante()
    {
        var tableId = await CreatePublicTableAsync();

        await _admin.InvokeAsync("UpdateTableSettings", tableId, Request(ante: 25m));

        var state = await WaitAsync(s => s.AnteAmount == 25m);
        state.AnteAmount.Should().Be(25m);
    }

    [Fact]
    public async Task UpdateTableSettings_Non_Admin_Throws()
    {
        var tableId = await CreatePublicTableAsync();
        var other   = BuildConnection(Guid.NewGuid());
        await other.StartAsync();
        try
        {
            var act = async () => await other.InvokeAsync("UpdateTableSettings", tableId, Request(ante: 25m));
            await act.Should().ThrowAsync<HubException>().WithMessage("*администратор*");
        }
        finally { await other.DisposeAsync(); }
    }

    // ── KickPlayer / BanPlayer ──────────────────────────────────────────────────

    [Fact]
    public async Task KickPlayer_Removes_Target_And_Notifies()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);

        var victimId = Guid.NewGuid();
        var victim   = BuildConnection(victimId);
        var kicked   = new TaskCompletionSource<string>();
        victim.On<string>("PlayerKicked", t => kicked.TrySetResult(t));
        await victim.StartAsync();
        try
        {
            await victim.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 2);

            await _admin.InvokeAsync("KickPlayer", tableId, victimId.ToString());

            (await kicked.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(tableId);
            var state = await WaitAsync(s => s.Seats.Count == 1);
            state.Seats.Should().ContainSingle(seat => seat.PlayerId == _adminId.ToString());
        }
        finally { await victim.DisposeAsync(); }
    }

    [Fact]
    public async Task BanPlayer_Blocks_Rejoin()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);

        var victimId = Guid.NewGuid();
        var victim   = BuildConnection(victimId);
        var banned   = new TaskCompletionSource<string>();
        victim.On<string>("PlayerBanned", t => banned.TrySetResult(t));
        await victim.StartAsync();
        try
        {
            await victim.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 2);

            await _admin.InvokeAsync("BanPlayer", tableId, victimId.ToString());
            (await banned.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(tableId);

            var rejoin = async () => await victim.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            await rejoin.Should().ThrowAsync<HubException>().WithMessage("*Забранен*");
        }
        finally { await victim.DisposeAsync(); }
    }

    [Fact]
    public async Task KickPlayer_Non_Admin_Throws()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);

        var otherId = Guid.NewGuid();
        var other   = BuildConnection(otherId);
        await other.StartAsync();
        try
        {
            await other.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 2);

            // other tries to kick the admin — not allowed.
            var act = async () => await other.InvokeAsync("KickPlayer", tableId, _adminId.ToString());
            await act.Should().ThrowAsync<HubException>();
        }
        finally { await other.DisposeAsync(); }
    }

    // ── DeleteTable ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteTable_Admin_Notifies_Group_And_Refunds()
    {
        var chips   = _factory.Services.GetRequiredService<SpyChipsService>();
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var deleted = new TaskCompletionSource<string>();
        _admin.On<string>("TableDeleted", t => deleted.TrySetResult(t));
        chips.Clear();

        await _admin.InvokeAsync("DeleteTable", tableId);

        (await deleted.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(tableId);
        // The remaining 200 chips (buy-in never wagered) are refunded to the admin.
        chips.Calls.Should().Contain(c => c.PlayerId == new PlayerId(_adminId) && c.Delta == 200m);
    }

    [Fact]
    public async Task DeleteTable_Non_Admin_Throws()
    {
        var tableId = await CreatePublicTableAsync();
        var other   = BuildConnection(Guid.NewGuid());
        await other.StartAsync();
        try
        {
            var act = async () => await other.InvokeAsync("DeleteTable", tableId);
            await act.Should().ThrowAsync<HubException>().WithMessage("*администратор*");
        }
        finally { await other.DisposeAsync(); }
    }

    // ── RequestStartRound / VoteStartRound ──────────────────────────────────────

    [Fact]
    public async Task VoteStartRound_All_Accept_Starts_Round()
    {
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        var p2Ch    = AttachUpdates(p2);
        var requested = new TaskCompletionSource<bool>();
        p2.On<object>("StartRoundRequested", _ => requested.TrySetResult(true));
        await p2.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 2);

            await _admin.InvokeAsync("RequestStartRound", tableId);
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Requester auto-votes yes; p2 accepting completes the vote and starts the round.
            await p2.InvokeAsync("VoteStartRound", tableId, true);

            var state = await WaitAsync(p2Ch, s => s.Phase == "BlindBet");
            state.Phase.Should().Be("BlindBet");
        }
        finally { await p2.DisposeAsync(); }
    }

    [Fact]
    public async Task VoteStartRound_Reject_Cancels_When_Fewer_Than_Two_Would_Remain()
    {
        // 2-player edge case: once the only other askable player says no, everyone who
        // was askable has responded, so the vote finalizes immediately — but only 1
        // funded yes-voter is left, which isn't enough to start a round.
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        var cancelled = new TaskCompletionSource<bool>();
        _admin.On<object>("StartRoundCancelled", _ => cancelled.TrySetResult(true));
        var requested = new TaskCompletionSource<bool>();
        p2.On<object>("StartRoundRequested", _ => requested.TrySetResult(true));
        await p2.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 2);

            await _admin.InvokeAsync("RequestStartRound", tableId);
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await p2.InvokeAsync("VoteStartRound", tableId, false);

            (await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        }
        finally { await p2.DisposeAsync(); }
    }

    [Fact]
    public async Task VoteStartRound_ThreePlayers_OneDeclines_RoundStartsWithoutBlocking()
    {
        // Regression test: a player who says no (or a 0-chip player who is never even
        // asked) must not be able to block the table forever. With 3 players, p3
        // declining must not cancel the round — it starts with admin + p2, and p3 stays
        // seated (Waiting) to be asked again next time.
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p3Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        var p3      = BuildConnection(p3Id);
        var p2Ch    = AttachUpdates(p2);
        var requested2 = new TaskCompletionSource<bool>();
        var requested3 = new TaskCompletionSource<bool>();
        p2.On<object>("StartRoundRequested", _ => requested2.TrySetResult(true));
        p3.On<object>("StartRoundRequested", _ => requested3.TrySetResult(true));
        await p2.StartAsync();
        await p3.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p3.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 3);

            await _admin.InvokeAsync("RequestStartRound", tableId);
            await requested2.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await requested3.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await p2.InvokeAsync("VoteStartRound", tableId, true);
            await p3.InvokeAsync("VoteStartRound", tableId, false);

            var state = await WaitAsync(p2Ch, s => s.Phase == "BlindBet");
            state.Phase.Should().Be("BlindBet");
            state.Seats.Single(s => s.PlayerId == _adminId.ToString()).Status.Should().Be("Active");
            state.Seats.Single(s => s.PlayerId == p2Id.ToString()).Status.Should().Be("Active");
            state.Seats.Single(s => s.PlayerId == p3Id.ToString()).Status.Should().Be("Waiting");
        }
        finally
        {
            await p2.DisposeAsync();
            await p3.DisposeAsync();
        }
    }

    [Fact]
    public async Task VoteStartRound_A_Player_Leaving_Mid_Vote_Does_Not_Keep_It_Open()
    {
        // Regression: a player who left during the vote stayed among the asked, so "everyone
        // answered" never came and the others waited out the whole countdown. With the vote's
        // 30 s timeout, a round seen within WaitAsync's 5 s can only come from the last answer.
        var tableId  = await CreatePublicTableAsync();
        var players  = Enumerable.Range(0, 3).Select(_ => BuildConnection(Guid.NewGuid())).ToList();
        var (accepter, decliner, leaver) = (players[0], players[1], players[2]);
        var updates  = AttachUpdates(accepter);
        var requested = new TaskCompletionSource<bool>();
        accepter.On<object>("StartRoundRequested", _ => requested.TrySetResult(true));
        foreach (var player in players) await player.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            foreach (var player in players)
                await player.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await WaitAsync(s => s.Seats.Count == 4);

            await _admin.InvokeAsync("RequestStartRound", tableId);
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await accepter.InvokeAsync("VoteStartRound", tableId, true);
            await decliner.InvokeAsync("VoteStartRound", tableId, false);
            await leaver.InvokeAsync("LeaveTable", tableId);

            var state = await WaitAsync(updates, s => s.Phase == "BlindBet");
            state.Seats.Should().HaveCount(3);
        }
        finally
        {
            foreach (var player in players) await player.DisposeAsync();
        }
    }

    // ── CallShowdown (direct) ───────────────────────────────────────────────────

    [Fact]
    public async Task CallShowdown_Forces_Round_To_Complete()
    {
        var spy     = _factory.Services.GetRequiredService<SpyShowdownService>();
        var tableId = await CreatePublicTableAsync();
        var p2      = BuildConnection(Guid.NewGuid());
        await p2.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _admin.InvokeAsync("StartRound", tableId);
            await p2.InvokeAsync("EndBlindBetting", tableId);
            await WaitAsync(s => s.Phase == "NormalBet");

            spy.ForceNextWinner(new PlayerId(_adminId));
            await _admin.InvokeAsync("CallShowdown", tableId);

            var state = await WaitAsync(s => s.Phase == "Complete");
            state.Phase.Should().Be("Complete");
        }
        finally { await p2.DisposeAsync(); }
    }

    // ── RefreshMyAvatar ─────────────────────────────────────────────────────────

    [Fact]
    public async Task RefreshMyAvatar_Updates_Seat_Avatar()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, "/avatars/old.png", null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        await _admin.InvokeAsync("RefreshMyAvatar", "/avatars/new.png", 5, 6, 120);

        var state = await WaitAsync(s => s.Seats.Any(seat => seat.AvatarUrl == "/avatars/new.png"));
        var seat  = state.Seats.Single(s => s.PlayerId == _adminId.ToString());
        seat.AvatarUrl.Should().Be("/avatars/new.png");
        seat.AvatarZoom.Should().Be(120);
    }

    // ── ChooseRevealCards ───────────────────────────────────────────────────────

    private async Task<string> CreateTableAndForceRoundCompleteAsync(HubConnection p2)
    {
        var spy     = _factory.Services.GetRequiredService<SpyShowdownService>();
        var tableId = await CreatePublicTableAsync(cardRevealPolicy: CardRevealPolicy.TimedChoiceReveal);

        await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await _admin.InvokeAsync("StartRound", tableId);
        await p2.InvokeAsync("EndBlindBetting", tableId);
        await WaitAsync(s => s.Phase == "NormalBet");

        spy.ForceNextWinner(new PlayerId(_adminId));
        await _admin.InvokeAsync("CallShowdown", tableId);
        await WaitAsync(s => s.Phase == "Complete");

        return tableId;
    }

    [Fact]
    public async Task ChooseRevealCards_Reveal_Exposes_Hand()
    {
        var p2 = BuildConnection(Guid.NewGuid());
        await p2.StartAsync();
        try
        {
            var tableId = await CreateTableAndForceRoundCompleteAsync(p2);

            await _admin.InvokeAsync("ChooseRevealCards", tableId, true);

            var state = await WaitAsync(s =>
                s.Seats.Any(seat => seat.PlayerId == _adminId.ToString() && seat.RevealedCards != null));
            var seat = state.Seats.Single(s => s.PlayerId == _adminId.ToString());
            seat.RevealedCards.Should().NotBeNull();
            seat.RevealedCards!.Should().HaveCount(3);
        }
        finally { await p2.DisposeAsync(); }
    }

    [Fact]
    public async Task ChooseRevealCards_Decline_Acknowledges_Caller()
    {
        var p2 = BuildConnection(Guid.NewGuid());
        await p2.StartAsync();
        var acked = new TaskCompletionSource<bool>();
        _admin.On("RevealChoiceAcknowledged", () => acked.TrySetResult(true));
        try
        {
            var tableId = await CreateTableAndForceRoundCompleteAsync(p2);

            await _admin.InvokeAsync("ChooseRevealCards", tableId, false);

            (await acked.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        }
        finally { await p2.DisposeAsync(); }
    }

    [Fact]
    public async Task ChooseRevealCards_Throws_During_Active_Betting()
    {
        var tableId = await CreatePublicTableAsync(cardRevealPolicy: CardRevealPolicy.TimedChoiceReveal);
        var p2      = BuildConnection(Guid.NewGuid());
        await p2.StartAsync();
        try
        {
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _admin.InvokeAsync("StartRound", tableId);
            await WaitAsync(s => s.Phase == "BlindBet");

            var act = async () => await _admin.InvokeAsync("ChooseRevealCards", tableId, true);

            await act.Should().ThrowAsync<HubException>();
        }
        finally { await p2.DisposeAsync(); }
    }

    // ── RejoinTable ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task RejoinTable_Restores_Seat_And_Redelivers_Hand()
    {
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        await p2.StartAsync();

        await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await _admin.InvokeAsync("StartRound", tableId);
        await WaitAsync(s => s.Phase == "BlindBet");

        // Drop p2's socket — the seat stays alive as Disconnected during the grace period.
        await p2.DisposeAsync();
        await WaitAsync(s => s.Seats.Any(seat => seat.PlayerId == p2Id.ToString() && seat.Status == "Disconnected"));

        var p2b   = BuildConnection(p2Id);
        var hand  = new TaskCompletionSource<List<CardDto>>();
        p2b.On<List<CardDto>>("HandDealt", h => hand.TrySetResult(h));
        await p2b.StartAsync();
        try
        {
            await p2b.InvokeAsync("RejoinTable", tableId);

            (await hand.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().HaveCount(3);
            var state = await WaitAsync(s =>
                s.Seats.Any(seat => seat.PlayerId == p2Id.ToString() && seat.Status != "Disconnected"));
            state.Seats.Single(s => s.PlayerId == p2Id.ToString()).Status.Should().NotBe("Disconnected");
        }
        finally { await p2b.DisposeAsync(); }
    }

    [Fact]
    public async Task RejoinTable_ReAcquires_The_Session_Lock()
    {
        // F2: OnDisconnectedAsync clears the Redis one-table-at-a-time lock as soon as the
        // socket drops, so PerformRejoinAsync must re-acquire it itself on reconnect — it must
        // not assume the lock still points here.
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        await p2.StartAsync();

        await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await _admin.InvokeAsync("StartRound", tableId);
        await WaitAsync(s => s.Phase == "BlindBet");

        // Only an Active/Light seat transitions to Disconnected — drop p2 mid-round.
        await p2.DisposeAsync();
        await WaitAsync(s => s.Seats.Any(seat => seat.PlayerId == p2Id.ToString() && seat.Status == "Disconnected"));

        var sessions = _factory.Services.GetRequiredService<SpySessionService>();
        sessions.Clear();

        var p2b = BuildConnection(p2Id);
        await p2b.StartAsync();
        try
        {
            await p2b.InvokeAsync("RejoinTable", tableId);

            sessions.JoinCalls.Should().Contain(new PlayerId(p2Id),
                "PerformRejoinAsync must call TryJoinTableAsync again, not assume the lock survived the disconnect");
        }
        finally { await p2b.DisposeAsync(); }
    }

    [Fact]
    public async Task RejoinTable_WhileAtAnotherTable_IsRejected_AndGracePeriodKeepsRunning()
    {
        var tableId = await CreatePublicTableAsync();
        var p2Id    = Guid.NewGuid();
        var p2      = BuildConnection(p2Id);
        await p2.StartAsync();

        await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await _admin.InvokeAsync("StartRound", tableId);
        await WaitAsync(s => s.Phase == "BlindBet");

        // Only an Active/Light seat transitions to Disconnected — drop p2 mid-round.
        await p2.DisposeAsync();
        await WaitAsync(s => s.Seats.Any(seat => seat.PlayerId == p2Id.ToString() && seat.Status == "Disconnected"));

        var sessions    = _factory.Services.GetRequiredService<SpySessionService>();
        var gracePeriod = _factory.Services.GetRequiredService<IDisconnectGracePeriodService>();
        var p2PlayerId  = new PlayerId(p2Id);
        gracePeriod.IsActive(p2PlayerId).Should().BeTrue("the grace period must be running right after the disconnect");

        // Simulate p2 having claimed a different table from another connection during the outage.
        sessions.AllowJoin = false;
        var p2b = BuildConnection(p2Id);
        await p2b.StartAsync();
        try
        {
            var act = async () => await p2b.InvokeAsync("RejoinTable", tableId);
            await act.Should().ThrowAsync<HubException>().WithMessage("*друга маса*");

            gracePeriod.IsActive(p2PlayerId).Should().BeTrue(
                "a rejected rejoin must not cancel the original seat's disconnect grace period");

            // Prove the grace period is still genuinely alive and functional, not just un-flagged.
            sessions.AllowJoin = true;
            await p2b.InvokeAsync("RejoinTable", tableId);
            var state = await WaitAsync(s =>
                s.Seats.Any(seat => seat.PlayerId == p2Id.ToString() && seat.Status != "Disconnected"));
            state.Seats.Single(s => s.PlayerId == p2Id.ToString()).Status.Should().NotBe("Disconnected");
        }
        finally
        {
            sessions.AllowJoin = true; // test isolation — the fixture's SpySessionService is shared
            await p2b.DisposeAsync();
        }
    }

    // ── RegisterSvarkaJoin (+ ContinueSvarka merge) ─────────────────────────────

    [Fact]
    public async Task RegisterSvarkaJoin_Lets_NonTied_Player_Enter_Continuation()
    {
        // Entry fee = pot ÷ tiedCount = 30 ÷ 2 = 15; new pot = 30 + 15 = 45.
        var spy   = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id  = Guid.NewGuid();
        var p3Id  = Guid.NewGuid();
        var p2    = BuildConnection(p2Id);
        var p3    = BuildConnection(p3Id);
        await p2.StartAsync();
        await p3.StartAsync();
        try
        {
            var tableId = await CreatePublicTableAsync();
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);  // pos:0 (dealer)
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);      // pos:1
            await p3.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);      // pos:2
            await _admin.InvokeAsync("StartRound", tableId);
            await p2.InvokeAsync("EndBlindBetting", tableId);
            // NormalBet order [pos:1, pos:2, pos:0]; tie admin & p2, p3 is the non-tied player.
            await p2.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await p3.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextTieBetween(new PlayerId(_adminId), new PlayerId(p2Id));
            await _admin.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitAsync(s => s.Phase == "Svarka");

            // p3 registers intent to join; the tied admin then continues without passing ids explicitly.
            await p3.InvokeAsync("RegisterSvarkaJoin", tableId, true);
            await _admin.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>());

            var state = await WaitAsync(s => s.Phase is "BlindBet" or "NormalBet");
            state.Pot.Should().Be(45m); // 30 carried + 15 entry fee from p3
        }
        finally
        {
            await p2.DisposeAsync();
            await p3.DisposeAsync();
        }
    }

    [Fact]
    public async Task RegisterSvarkaJoin_After_ContinueSvarka_Already_Ran_Throws_Instead_Of_Silently_Doing_Nothing()
    {
        // Regression test: previously a RegisterSvarkaJoin call that lost the race against the
        // tied player's ContinueSvarka (e.g. arriving a moment too late) was silently ignored —
        // the player saw no confirmation and no error, just nothing happening. Now the hub tells
        // them explicitly that the svarka already moved on, instead of failing silently.
        var spy   = _factory.Services.GetRequiredService<SpyShowdownService>();
        var p2Id  = Guid.NewGuid();
        var p3Id  = Guid.NewGuid();
        var p2    = BuildConnection(p2Id);
        var p3    = BuildConnection(p3Id);
        await p2.StartAsync();
        await p3.StartAsync();
        try
        {
            var tableId = await CreatePublicTableAsync();
            await _admin.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p2.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await p3.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
            await _admin.InvokeAsync("StartRound", tableId);
            await p2.InvokeAsync("EndBlindBetting", tableId);
            await p2.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await p3.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            spy.ForceNextTieBetween(new PlayerId(_adminId), new PlayerId(p2Id));
            await _admin.InvokeAsync("PlaceBet", tableId, "Call", 0m);
            await WaitAsync(s => s.Phase == "Svarka");

            // Tied player continues without waiting for p3's response at all.
            await _admin.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>());
            await WaitAsync(s => s.Phase is "BlindBet" or "NormalBet");

            // p3's join click arrives after the svarka already moved on.
            var act = async () => await p3.InvokeAsync("RegisterSvarkaJoin", tableId, true);
            await act.Should().ThrowAsync<HubException>().WithMessage("*продължи*");
        }
        finally
        {
            await p2.DisposeAsync();
            await p3.DisposeAsync();
        }
    }

    // ── Кибик: public auto-approve + StopWatching ───────────────────────────────

    [Fact]
    public async Task WatchTable_Public_AutoApproves_Observer_And_StopWatching_Removes()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId = Guid.NewGuid();
        var obs   = BuildConnection(obsId);
        var obsCh = AttachUpdates(obs);
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTable", tableId);
            var watching = await WaitAsync(obsCh, s => s.Observers != null && s.Observers.Count == 1);
            watching.Observers!.Single().PlayerId.Should().Be(obsId.ToString());
            watching.Observers!.Single().IsApproved.Should().BeTrue();

            // StopWatching removes the observer from the SignalR group before broadcasting,
            // so the removal update lands on the admin's channel, not the observer's.
            await obs.InvokeAsync("StopWatching", tableId);
            var stopped = await WaitAsync(s => s.Observers == null || s.Observers.Count == 0);
            (stopped.Observers ?? []).Should().BeEmpty();
        }
        finally { await obs.DisposeAsync(); }
    }

    [Fact]
    public async Task WatchTable_Rejected_When_Kibik_Disabled()
    {
        await _admin.InvokeAsync("CreateTable", Request(allowKibik: false));
        var tableId = (await WaitAsync()).TableId;

        var obs = BuildConnection(Guid.NewGuid());
        await obs.StartAsync();
        try
        {
            var act = async () => await obs.InvokeAsync("WatchTable", tableId);
            await act.Should().ThrowAsync<HubException>().WithMessage("*кибиц*");
        }
        finally { await obs.DisposeAsync(); }
    }

    [Fact]
    public async Task WatchTableWithPassword_Wrong_Password_Throws()
    {
        await _admin.InvokeAsync("CreateTable", Request(password: "secret"));
        var tableId = (await WaitAsync()).TableId;

        var obs = BuildConnection(Guid.NewGuid());
        await obs.StartAsync();
        try
        {
            var act = async () => await obs.InvokeAsync("WatchTableWithPassword", tableId, "nope");
            await act.Should().ThrowAsync<HubException>().WithMessage("*парола*");
        }
        finally { await obs.DisposeAsync(); }
    }

    // ── Кибик: private table approval flow ──────────────────────────────────────

    [Fact]
    public async Task ApproveKibik_Admits_Pending_Observer_On_Private_Table()
    {
        await _admin.InvokeAsync("CreateTable", Request(password: "secret"));
        var tableId = (await WaitAsync()).TableId;
        await _admin.InvokeAsync("JoinTableWithPassword", tableId, 200m, "secret", null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId    = Guid.NewGuid();
        var obs      = BuildConnection(obsId);
        var pending  = new TaskCompletionSource<bool>();
        var approved = new TaskCompletionSource<bool>();
        obs.On<object>("KibikPending",  _ => pending.TrySetResult(true));
        obs.On<object>("KibikApproved", _ => approved.TrySetResult(true));
        var requested = new TaskCompletionSource<string>();
        _admin.On<KibikRequestPayload>("KibikRequested", p => requested.TrySetResult(p.playerId));
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTableWithPassword", tableId, "secret");
            await pending.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var observerId = await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));
            observerId.Should().Be(obsId.ToString());

            await _admin.InvokeAsync("ApproveKibik", tableId, obsId.ToString());

            (await approved.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
            var state = await WaitAsync(s => s.Observers != null
                && s.Observers.Any(o => o.PlayerId == obsId.ToString() && o.IsApproved));
            state.Observers!.Single(o => o.PlayerId == obsId.ToString()).IsApproved.Should().BeTrue();
        }
        finally { await obs.DisposeAsync(); }
    }

    [Fact]
    public async Task DenyKibik_Rejects_Pending_Observer()
    {
        await _admin.InvokeAsync("CreateTable", Request(password: "secret"));
        var tableId = (await WaitAsync()).TableId;
        await _admin.InvokeAsync("JoinTableWithPassword", tableId, 200m, "secret", null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId  = Guid.NewGuid();
        var obs    = BuildConnection(obsId);
        var denied = new TaskCompletionSource<bool>();
        obs.On<object>("KibikDenied", _ => denied.TrySetResult(true));
        var requested = new TaskCompletionSource<bool>();
        _admin.On<KibikRequestPayload>("KibikRequested", _ => requested.TrySetResult(true));
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTableWithPassword", tableId, "secret");
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await _admin.InvokeAsync("DenyKibik", tableId, obsId.ToString());

            (await denied.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        }
        finally { await obs.DisposeAsync(); }
    }

    // ── Кибик: request-to-play approval flow ────────────────────────────────────

    [Fact]
    public async Task ApproveKibikJoin_Seats_The_Observer_As_Player()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId    = Guid.NewGuid();
        var obs      = BuildConnection(obsId);
        var obsCh    = AttachUpdates(obs);
        var joinReq  = new TaskCompletionSource<string>();
        var approved = new TaskCompletionSource<bool>();
        obs.On<object>("KibikJoinApproved", _ => approved.TrySetResult(true));
        _admin.On<KibikRequestPayload>("KibikJoinRequested", p => joinReq.TrySetResult(p.playerId));
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTable", tableId);
            await WaitAsync(obsCh, s => s.Observers != null && s.Observers.Count == 1);

            await obs.InvokeAsync("RequestJoinAsPlayer", tableId, 300m, null, null, null, null);
            var requester = await joinReq.Task.WaitAsync(TimeSpan.FromSeconds(5));
            requester.Should().Be(obsId.ToString());

            await _admin.InvokeAsync("ApproveKibikJoin", tableId, obsId.ToString(), 300m, null, null, null, null);

            (await approved.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
            var state = await WaitAsync(s => s.Seats.Any(seat => seat.PlayerId == obsId.ToString()));
            state.Seats.Should().Contain(seat => seat.PlayerId == obsId.ToString());
            (state.Observers ?? []).Should().NotContain(o => o.PlayerId == obsId.ToString());
        }
        finally { await obs.DisposeAsync(); }
    }

    [Fact]
    public async Task ApproveKibikJoin_InsufficientBalance_ObserverStaysObserver()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId   = Guid.NewGuid();
        var obs     = BuildConnection(obsId);
        var obsCh   = AttachUpdates(obs);
        var joinReq = new TaskCompletionSource<string>();
        _admin.On<KibikRequestPayload>("KibikJoinRequested", p => joinReq.TrySetResult(p.playerId));
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTable", tableId);
            await WaitAsync(obsCh, s => s.Observers != null && s.Observers.Count == 1);

            await obs.InvokeAsync("RequestJoinAsPlayer", tableId, 300m, null, null, null, null);
            var requester = await joinReq.Task.WaitAsync(TimeSpan.FromSeconds(5));
            requester.Should().Be(obsId.ToString());

            var spy = _factory.Services.GetRequiredService<SpyChipsService>();
            spy.SetDebitResult(new PlayerId(obsId), ChipDebitResult.InsufficientBalance);

            var act = async () => await _admin.InvokeAsync(
                "ApproveKibikJoin", tableId, obsId.ToString(), 300m, null, null, null, null);

            (await act.Should().ThrowAsync<HubException>())
                .WithMessage("*Нямаш достатъчно стотинки*");

            // Nothing broadcasts on a failed buy-in (no seat, no observer-list change) — pull a
            // fresh snapshot explicitly instead of waiting for a TableUpdated that never fires.
            await obs.InvokeAsync("RequestTableState", tableId);
            var state = await WaitAsync(obsCh);
            state.Seats.Should().NotContain(seat => seat.PlayerId == obsId.ToString());
            (state.Observers ?? []).Should().Contain(o => o.PlayerId == obsId.ToString(),
                "an insufficient-balance buy-in must leave the kibik as an observer, not drop them");
        }
        finally { await obs.DisposeAsync(); }
    }

    [Fact]
    public async Task DenyKibikJoin_Notifies_Observer()
    {
        var tableId = await CreatePublicTableAsync();
        await _admin.InvokeAsync("JoinTable", tableId, 200m, null, null, null, null);
        await WaitAsync(s => s.Seats.Count == 1);

        var obsId   = Guid.NewGuid();
        var obs     = BuildConnection(obsId);
        var obsCh   = AttachUpdates(obs);
        var joinReq = new TaskCompletionSource<bool>();
        var denied  = new TaskCompletionSource<bool>();
        obs.On<object>("KibikJoinDenied", _ => denied.TrySetResult(true));
        _admin.On<KibikRequestPayload>("KibikJoinRequested", _ => joinReq.TrySetResult(true));
        await obs.StartAsync();
        try
        {
            await obs.InvokeAsync("WatchTable", tableId);
            await WaitAsync(obsCh, s => s.Observers != null && s.Observers.Count == 1);

            await obs.InvokeAsync("RequestJoinAsPlayer", tableId, 300m, null, null, null, null);
            await joinReq.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await _admin.InvokeAsync("DenyKibikJoin", tableId, obsId.ToString());

            (await denied.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        }
        finally { await obs.DisposeAsync(); }
    }
}

// Minimal shapes for the hub's anonymous event payloads (property names match the wire format).
file sealed record KibikRequestPayload(string tableId, string playerId, string displayName);

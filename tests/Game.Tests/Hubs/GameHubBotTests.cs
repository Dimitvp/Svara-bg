using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// B2: a player whose token carries is_bot sits as a house bot — flagged on its seat for the
/// "БОТ" badge, and left out of the RoundCompletedEvent so bots never reach Stats.
/// </summary>
public sealed class GameHubBotTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection          _creator = null!;
    private Channel<TableStateDto> _updates = null!;
    private readonly List<HubConnection> _players = [];

    public GameHubBotTests(TestWebApplicationFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        _updates = Channel.CreateUnbounded<TableStateDto>();
        _creator = Connection(Guid.NewGuid(), isBot: false);
        _creator.On<TableStateDto>("TableUpdated", s => _updates.Writer.TryWrite(s));
        await _creator.StartAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var player in _players) await player.DisposeAsync();
        await _creator.DisposeAsync();
    }

    private HubConnection Connection(Guid playerId, bool isBot)
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/gamehub?playerId={playerId}&isBot={isBot}", options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

    // The creator only watches (it is in the table group without a seat).
    private async Task<string> CreateTableAsync()
    {
        await _creator.InvokeAsync("CreateTable", new CreateTableRequest(
            ThreeSevensVariant.SevensBeat, TwoSevensEnabled: true, MaxBlindCircles: 2, AnteAmount: 10m));
        return (await WaitForUpdateAsync(_ => true)).TableId;
    }

    private async Task<(HubConnection Connection, Guid PlayerId)> SeatAsync(string tableId, bool isBot)
    {
        var playerId   = Guid.NewGuid();
        var connection = Connection(playerId, isBot);
        _players.Add(connection);
        await connection.StartAsync();
        await connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        return (connection, playerId);
    }

    private async Task<TableStateDto> WaitForUpdateAsync(Func<TableStateDto, bool> predicate)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var state in _updates.Reader.ReadAllAsync(cts.Token))
            if (predicate(state)) return state;
        throw new InvalidOperationException("Channel closed without matching state.");
    }

    // Dealer is seat 0 on the first hand, so the second seat acts first. Nobody blinds, both call,
    // and the forced winner keeps the showdown from ending in a Svarka.
    private async Task PlayHandToShowdownAsync(
        string tableId, HubConnection firstSeat, HubConnection secondSeat, Guid winner)
    {
        await firstSeat.InvokeAsync("StartRound", tableId);
        await secondSeat.InvokeAsync("EndBlindBetting", tableId);
        await secondSeat.InvokeAsync("PlaceBet", tableId, "Call", 0m);
        _factory.Services.GetRequiredService<SpyShowdownService>().ForceNextWinner(new PlayerId(winner));
        await firstSeat.InvokeAsync("PlaceBet", tableId, "Call", 0m);
        await WaitForUpdateAsync(s => s.Phase == "Complete");
    }

    [Fact]
    public async Task A_Bot_Token_Sits_As_A_Bot_And_A_Player_Token_Does_Not()
    {
        var tableId = await CreateTableAsync();
        var (_, humanId) = await SeatAsync(tableId, isBot: false);
        var (_, botId)   = await SeatAsync(tableId, isBot: true);

        var state = await WaitForUpdateAsync(s => s.Seats.Count == 2);

        state.Seats.Single(s => s.PlayerId == humanId.ToString()).IsBot.Should().BeFalse();
        state.Seats.Single(s => s.PlayerId == botId.ToString()).IsBot.Should().BeTrue();
    }

    [Fact]
    public async Task A_Hand_With_A_Bot_Reports_Only_The_Human_To_Stats()
    {
        var publisher = _factory.Services.GetRequiredService<SpyRoundEventPublisher>();
        publisher.Clear();
        var tableId = await CreateTableAsync();
        var (human, humanId) = await SeatAsync(tableId, isBot: false);
        var (bot, _)         = await SeatAsync(tableId, isBot: true);

        await PlayHandToShowdownAsync(tableId, human, bot, winner: humanId);

        var evt = publisher.Published.Should().ContainSingle().Subject;
        evt.Participants.Should().ContainSingle(p => p.PlayerId == humanId);
        evt.PotSize.Should().Be(20m, "the pot is the whole pot, bots' antes included");
    }

    [Fact]
    public async Task A_Hand_Played_Only_By_Bots_Reports_Nothing_To_Stats()
    {
        var publisher = _factory.Services.GetRequiredService<SpyRoundEventPublisher>();
        publisher.Clear();
        var tableId = await CreateTableAsync();
        var (bot1, bot1Id) = await SeatAsync(tableId, isBot: true);
        var (bot2, _)      = await SeatAsync(tableId, isBot: true);

        await PlayHandToShowdownAsync(tableId, bot1, bot2, winner: bot1Id);

        publisher.Published.Should().BeEmpty();
    }

    // A table a bot created and runs: nobody would ever answer the watcher's request.
    [Fact]
    public async Task A_Watcher_Sits_Down_Without_Approval_At_A_Table_A_Bot_Runs()
    {
        var botId   = Guid.NewGuid();
        var bot     = Connection(botId, isBot: true);
        var created = new TaskCompletionSource<string>();
        _players.Add(bot);
        bot.On<TableStateDto>("TableUpdated", s => created.TrySetResult(s.TableId));
        await bot.StartAsync();
        await bot.InvokeAsync("CreateTable", new CreateTableRequest(
            ThreeSevensVariant.SevensBeat, TwoSevensEnabled: true, MaxBlindCircles: 2, AnteAmount: 10m));
        var tableId = await created.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await bot.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);

        var watcherId = Guid.NewGuid();
        var watcher   = Connection(watcherId, isBot: false);
        var seated    = new TaskCompletionSource();
        _players.Add(watcher);
        watcher.On<TableStateDto>("TableUpdated", s =>
        {
            if (s.Seats.Any(seat => seat.PlayerId == watcherId.ToString())) seated.TrySetResult();
        });
        await watcher.StartAsync();
        await watcher.InvokeAsync("WatchTable", tableId);
        await watcher.InvokeAsync("RequestJoinAsPlayer", tableId, 300m, null, null, null, null);

        await seated.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}

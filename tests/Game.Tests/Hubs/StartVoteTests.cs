using System.Threading.Channels;

namespace Svara.Game.Tests.Hubs;

/// <summary>
/// The start-round vote's server side: the server closes a vote by itself when its time is up,
/// a client that lost an open vote (the page was left and reopened) is shown it again, and a
/// seat whose player never answers is eventually removed. The vote lasts only a moment here.
/// </summary>
public sealed class StartVoteTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private static readonly TimeSpan VoteTimeout = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Wait        = TimeSpan.FromSeconds(5);

    private readonly WebApplicationFactory<Program> _factory;
    private readonly List<HubConnection>            _connections = [];

    public StartVoteTests(TestWebApplicationFactory factory)
        => _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartVoteService>(sp =>
                ActivatorUtilities.CreateInstance<StartVoteService>(sp, VoteTimeout))));

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var connection in _connections)
            await connection.DisposeAsync();
    }

    private sealed record Player(Guid Id, HubConnection Connection, Channel<TableStateDto> Updates, Channel<string> Events);

    private async Task<Player> ConnectAsync()
    {
        var id         = Guid.NewGuid();
        var connection = new HubConnectionBuilder()
            .WithUrl($"http://localhost/gamehub?playerId={id}", options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

        var updates = Channel.CreateUnbounded<TableStateDto>();
        var events  = Channel.CreateUnbounded<string>();
        connection.On<TableStateDto>("TableUpdated", s => updates.Writer.TryWrite(s));
        foreach (var name in new[] { "StartRoundRequested", "StartRoundCancelled", "RemovedAsAbandoned" })
            connection.On<object>(name, _ => events.Writer.TryWrite(name));

        await connection.StartAsync();
        _connections.Add(connection);
        return new Player(id, connection, updates, events);
    }

    private async Task<(string TableId, Player[] Players)> SeatPlayersAsync(int count)
    {
        var players = new Player[count];
        for (var i = 0; i < count; i++) players[i] = await ConnectAsync();

        await players[0].Connection.InvokeAsync("CreateTable", new CreateTableRequest(
            ThreeSevensVariant.SevensBeat, TwoSevensEnabled: true, MaxBlindCircles: 2, AnteAmount: 10m));
        var tableId = (await NextAsync(players[0].Updates)).TableId;

        foreach (var player in players)
            await player.Connection.InvokeAsync("JoinTable", tableId, 500m, null, null, null, null);
        await NextAsync(players[0].Updates, s => s.Seats.Count == count);

        return (tableId, players);
    }

    private static async Task<T> NextAsync<T>(Channel<T> channel, Func<T, bool>? predicate = null)
    {
        using var cts = new CancellationTokenSource(Wait);
        await foreach (var item in channel.Reader.ReadAllAsync(cts.Token))
            if (predicate is null || predicate(item))
                return item;
        throw new InvalidOperationException("Channel closed.");
    }

    private static Task<string> NextEventAsync(Player player, string name)
        => NextAsync(player.Events, e => e == name);

    [Fact]
    public async Task Server_Starts_The_Round_When_A_Vote_Times_Out_With_Nobody_Closing_It()
    {
        var (tableId, players) = await SeatPlayersAsync(3);
        var (requester, accepter) = (players[0], players[1]);

        await requester.Connection.InvokeAsync("RequestStartRound", tableId);
        await NextEventAsync(accepter, "StartRoundRequested");
        await accepter.Connection.InvokeAsync("VoteStartRound", tableId, true);

        // The third player never answers and no client calls FinalizeStartRound.
        var state = await NextAsync(accepter.Updates, s => s.Phase == "BlindBet");

        state.Seats.Single(s => s.PlayerId == players[2].Id.ToString()).Status.Should().Be("Waiting");
    }

    [Fact]
    public async Task Requesting_A_Start_While_A_Vote_Is_Open_Shows_The_Caller_That_Vote()
    {
        var (tableId, players) = await SeatPlayersAsync(2);
        var requester = players[0];

        await requester.Connection.InvokeAsync("RequestStartRound", tableId);
        await NextEventAsync(requester, "StartRoundRequested");

        var again = () => requester.Connection.InvokeAsync("RequestStartRound", tableId);

        await again.Should().NotThrowAsync();
        (await NextEventAsync(requester, "StartRoundRequested")).Should().NotBeNull();
    }

    [Fact]
    public async Task Requesting_Table_State_While_A_Vote_Is_Open_Shows_A_Seated_Player_That_Vote()
    {
        var (tableId, players) = await SeatPlayersAsync(2);
        var (requester, other) = (players[0], players[1]);

        await requester.Connection.InvokeAsync("RequestStartRound", tableId);
        await NextEventAsync(other, "StartRoundRequested");

        await other.Connection.InvokeAsync("RequestTableState", tableId);

        (await NextEventAsync(other, "StartRoundRequested")).Should().NotBeNull();
    }

    [Fact]
    public async Task A_Player_Who_Never_Answers_Is_Removed_From_The_Table()
    {
        var (tableId, players) = await SeatPlayersAsync(2);
        var (requester, absent) = (players[0], players[1]);

        for (var vote = 0; vote < Seat.MaxUnansweredStartVotes; vote++)
        {
            await requester.Connection.InvokeAsync("RequestStartRound", tableId);
            await NextEventAsync(requester, "StartRoundCancelled");
        }

        await NextEventAsync(absent, "RemovedAsAbandoned");
        var state = await NextAsync(requester.Updates, s => s.Seats.Count == 1);
        state.Seats.Single().PlayerId.Should().Be(requester.Id.ToString());
    }

    [Fact]
    public async Task A_Player_Who_Declines_Is_Not_Treated_As_Absent()
    {
        var (tableId, players) = await SeatPlayersAsync(2);
        var (requester, decliner) = (players[0], players[1]);

        for (var vote = 0; vote < Seat.MaxUnansweredStartVotes; vote++)
        {
            await requester.Connection.InvokeAsync("RequestStartRound", tableId);
            await NextEventAsync(decliner, "StartRoundRequested");
            await decliner.Connection.InvokeAsync("VoteStartRound", tableId, false);
            await NextEventAsync(requester, "StartRoundCancelled");
        }

        await requester.Connection.InvokeAsync("RequestTableState", tableId);
        var state = await NextAsync(requester.Updates, s => s.Seats.Count == 2);
        state.Seats.Should().HaveCount(2);
    }
}

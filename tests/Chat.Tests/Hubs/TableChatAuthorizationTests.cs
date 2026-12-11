using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Svara.Chat.Tests.Hubs;

/// <summary>
/// F2e: a table's chat is only for its participants. Who is a participant (seated — including the
/// disconnect grace period — or an approved observer; not a pending observer, not a stranger, also
/// on a private table) is the Game service's answer, covered by Game.Tests' TableParticipantsTests;
/// here the fake plays Game and these tests cover what ChatHub does with that answer.
/// </summary>
public sealed class TableChatAuthorizationTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private readonly List<HubConnection> _connections = [];
    private readonly Guid _tableId = Guid.NewGuid();

    public TableChatAuthorizationTests(TestWebApplicationFactory factory) => _factory = factory;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var connection in _connections) await connection.DisposeAsync();
    }

    private async Task<HubConnection> ConnectAsync(string userId, bool guest = false)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl($"http://localhost/chathub?userId={userId}&displayName=Player{(guest ? "&isGuest=true" : "")}",
                options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .AddJsonProtocol(options =>
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
        await connection.StartAsync();
        _connections.Add(connection);
        return connection;
    }

    private async Task<(HubConnection Connection, Channel<GlobalChatMessage> Received)> JoinedParticipantAsync(string userId)
    {
        _factory.Participants.Add(_tableId, userId);
        var connection = await ConnectAsync(userId);
        var received   = Channel.CreateUnbounded<GlobalChatMessage>();
        connection.On<GlobalChatMessage>("TableMessage", m => received.Writer.TryWrite(m));
        await connection.InvokeAsync("JoinTable", _tableId.ToString());
        return (connection, received);
    }

    private static async Task<GlobalChatMessage> NextAsync(Channel<GlobalChatMessage> channel)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await channel.Reader.ReadAsync(cts.Token);
    }

    [Fact]
    public async Task Participant_Can_Join_And_Receives_Table_Messages()
    {
        var (sender, _)     = await JoinedParticipantAsync(Guid.NewGuid().ToString());
        var (_, received)   = await JoinedParticipantAsync(Guid.NewGuid().ToString());

        await sender.InvokeAsync("SendToTable", _tableId.ToString(), "здравей");

        (await NextAsync(received)).Content.Should().Be("здравей");
    }

    [Fact]
    public async Task Non_Participant_Cannot_Join()
    {
        var stranger = await ConnectAsync(Guid.NewGuid().ToString());

        var join = () => stranger.InvokeAsync("JoinTable", _tableId.ToString());

        await join.Should().ThrowAsync<HubException>().WithMessage("*само за играчите и кибиците*");
    }

    [Fact]
    public async Task Unknown_Table_Or_Unreachable_Game_Denies_Joining()
    {
        // The provider answers "nobody" for both — fail closed.
        var player = await ConnectAsync(Guid.NewGuid().ToString());

        var join = () => player.InvokeAsync("JoinTable", Guid.NewGuid().ToString());

        await join.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task Non_Participant_Cannot_Write_Even_Without_Joining()
    {
        var (_, received) = await JoinedParticipantAsync(Guid.NewGuid().ToString());
        var stranger      = await ConnectAsync(Guid.NewGuid().ToString());

        var send = () => stranger.InvokeAsync("SendToTable", _tableId.ToString(), "спам");

        await send.Should().ThrowAsync<HubException>().WithMessage("*могат да пишат*");
        await Task.Delay(300);
        received.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task Guest_Participant_Can_Read_But_Still_Not_Write()
    {
        var guestId = Guid.NewGuid().ToString();
        _factory.Participants.Add(_tableId, guestId);
        var guest = await ConnectAsync(guestId, guest: true);

        await guest.InvokeAsync("JoinTable", _tableId.ToString());
        var send = () => guest.InvokeAsync("SendToTable", _tableId.ToString(), "здравей");

        await send.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
    }

    [Fact]
    public async Task Player_Who_Is_No_Longer_A_Participant_Stops_Receiving()
    {
        var (sender, _)         = await JoinedParticipantAsync(Guid.NewGuid().ToString());
        var kickedId            = Guid.NewGuid().ToString();
        var (_, kickedReceived) = await JoinedParticipantAsync(kickedId);

        await sender.InvokeAsync("SendToTable", _tableId.ToString(), "преди");
        (await NextAsync(kickedReceived)).Content.Should().Be("преди");

        // Kicked, banned, left or the table deleted — Game no longer lists them. Their client never
        // leaves the group itself (a modified client would not).
        _factory.Participants.Remove(_tableId, kickedId);
        await sender.InvokeAsync("SendToTable", _tableId.ToString(), "след");

        await Task.Delay(300);
        kickedReceived.Reader.TryRead(out _).Should().BeFalse("a former participant must not get the table's messages");
    }

    [Fact]
    public async Task Rejoin_After_A_Reconnect_Works_While_Still_A_Participant()
    {
        // A dropped player stays a participant through the disconnect grace period, so the new
        // connection's JoinTable (F2b reconnect handling) is accepted.
        var userId = Guid.NewGuid().ToString();
        var (first, _) = await JoinedParticipantAsync(userId);
        await first.StopAsync();

        var reconnected = await ConnectAsync(userId);
        var join = () => reconnected.InvokeAsync("JoinTable", _tableId.ToString());

        await join.Should().NotThrowAsync();
    }
}

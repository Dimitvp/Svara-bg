using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Services;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Svara.Chat.Tests.Hubs;

public sealed class ChatHubTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection _connection = null!;
    private readonly string _userId = Guid.NewGuid().ToString();

    public ChatHubTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _connection = BuildConnection(_userId);
        await _connection.StartAsync();
        // StartAsync returns when the WebSocket handshake is done; OnConnectedAsync runs server-side
        // asynchronously. Give it a moment to register the connection in the tracker.
        await Task.Delay(100);
    }

    public async Task DisposeAsync()
        => await _connection.DisposeAsync();

    // ── helpers ───────────────────────────────────────────────────────────────

    private HubConnection BuildConnection(string userId, string displayName = "Test User")
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/chathub?userId={userId}&displayName={Uri.EscapeDataString(displayName)}",
                options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .AddJsonProtocol(options =>
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

    private HubConnection BuildGuestConnection(string userId, string displayName = "Guest1234")
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/chathub?userId={userId}&displayName={Uri.EscapeDataString(displayName)}&isGuest=true",
                options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .AddJsonProtocol(options =>
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

    private static async Task<T> WaitAsync<T>(Channel<T> channel, int timeoutSeconds = 5)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try   { return await channel.Reader.ReadAsync(cts.Token); }
        catch (OperationCanceledException) { throw new TimeoutException($"Timed out waiting for {typeof(T).Name}."); }
    }

    // ── JoinGlobal ────────────────────────────────────────────────────────────

    [Fact]
    public async Task JoinGlobal_ReceivesRecentGlobalMessages()
    {
        // Seed a message directly into the buffer so we know there is at least one to receive.
        var buffer = _factory.Services.GetRequiredService<IGlobalMessageBuffer>();
        var seeded = new GlobalChatMessage
        {
            MessageId  = Guid.NewGuid(),
            SenderId   = "seed-user",
            SenderName = "Seed",
            Content    = $"seed-{Guid.NewGuid()}",
            SentAt     = DateTimeOffset.UtcNow,
            Channel    = ChatChannel.Global,
        };
        await buffer.AddAsync(seeded);

        var ch = Channel.CreateUnbounded<IReadOnlyList<GlobalChatMessage>>();
        _connection.On<IReadOnlyList<GlobalChatMessage>>("RecentGlobalMessages",
            msgs => ch.Writer.TryWrite(msgs));

        await _connection.InvokeAsync("JoinGlobal");

        var received = await WaitAsync(ch);
        received.Should().Contain(m => m.MessageId == seeded.MessageId);
    }

    // ── SendGlobal ────────────────────────────────────────────────────────────

    [Fact]
    public async Task SendGlobal_BroadcastsToAllGroupMembers()
    {
        var ch1 = Channel.CreateUnbounded<GlobalChatMessage>();
        var ch2 = Channel.CreateUnbounded<GlobalChatMessage>();

        var conn2 = BuildConnection(Guid.NewGuid().ToString());
        _connection.On<GlobalChatMessage>("GlobalMessage", m => ch1.Writer.TryWrite(m));
        conn2.On<GlobalChatMessage>("GlobalMessage",       m => ch2.Writer.TryWrite(m));

        await conn2.StartAsync();
        try
        {
            await _connection.InvokeAsync("JoinGlobal");
            await conn2.InvokeAsync("JoinGlobal");

            var uniqueContent = $"hello-{Guid.NewGuid()}";
            await _connection.InvokeAsync("SendGlobal", uniqueContent);

            var msg1 = await WaitAsync(ch1);
            var msg2 = await WaitAsync(ch2);

            msg1.Content.Should().Be(uniqueContent);
            msg1.Channel.Should().Be(ChatChannel.Global);
            msg2.Content.Should().Be(uniqueContent);
        }
        finally
        {
            await conn2.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendGlobal_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid().ToString());
        await guestConn.StartAsync();
        try
        {
            var act = async () => await guestConn.InvokeAsync("SendGlobal", "hello");
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendGlobal_EmptyContent_ThrowsHubException()
    {
        await _connection.InvokeAsync("JoinGlobal");
        var act = async () => await _connection.InvokeAsync("SendGlobal", "");
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendGlobal_WhitespaceContent_ThrowsHubException()
    {
        await _connection.InvokeAsync("JoinGlobal");
        var act = async () => await _connection.InvokeAsync("SendGlobal", "   ");
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendGlobal_ContentOver500Chars_ThrowsHubException()
    {
        await _connection.InvokeAsync("JoinGlobal");
        var act = async () => await _connection.InvokeAsync("SendGlobal", new string('x', 501));
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendGlobal_ContentExactly500Chars_Succeeds()
    {
        var ch = Channel.CreateUnbounded<GlobalChatMessage>();
        _connection.On<GlobalChatMessage>("GlobalMessage", m => ch.Writer.TryWrite(m));

        await _connection.InvokeAsync("JoinGlobal");
        await _connection.InvokeAsync("SendGlobal", new string('a', 500));

        var msg = await WaitAsync(ch);
        msg.Content.Should().HaveLength(500);
    }

    // ── LeaveGlobal ───────────────────────────────────────────────────────────

    [Fact]
    public async Task LeaveGlobal_NoLongerReceivesMessages()
    {
        var ch = Channel.CreateUnbounded<GlobalChatMessage>();
        _connection.On<GlobalChatMessage>("GlobalMessage", m => ch.Writer.TryWrite(m));

        // Confirm membership: join, send, receive.
        await _connection.InvokeAsync("JoinGlobal");
        await _connection.InvokeAsync("SendGlobal", "before-leave");
        var before = await WaitAsync(ch);
        before.Content.Should().Be("before-leave");

        // Leave the group.
        await _connection.InvokeAsync("LeaveGlobal");

        // A second connection sends to global — the first should NOT receive it.
        var conn2 = BuildConnection(Guid.NewGuid().ToString());
        await conn2.StartAsync();
        try
        {
            await conn2.InvokeAsync("JoinGlobal");
            await conn2.InvokeAsync("SendGlobal", $"after-leave-{Guid.NewGuid()}");

            await Task.Delay(500); // allow delivery time to elapse
            ch.Reader.TryRead(out _).Should().BeFalse("left group should not receive broadcasts");
        }
        finally
        {
            await conn2.DisposeAsync();
        }
    }

    // ── SendToTable ───────────────────────────────────────────────────────────

    [Fact]
    public async Task JoinTable_ThenSendToTable_CallerReceivesOwnMessage()
    {
        var ch = Channel.CreateUnbounded<GlobalChatMessage>();
        _connection.On<GlobalChatMessage>("TableMessage", m => ch.Writer.TryWrite(m));

        var tableId = Guid.NewGuid().ToString();
        _factory.Participants.Add(Guid.Parse(tableId), _userId);
        await _connection.InvokeAsync("JoinTable", tableId);

        var content = $"table-msg-{Guid.NewGuid()}";
        await _connection.InvokeAsync("SendToTable", tableId, content);

        var msg = await WaitAsync(ch);
        msg.Content.Should().Be(content);
        msg.Channel.Should().Be(ChatChannel.Table);
    }

    [Fact]
    public async Task SendToTable_OnlyTableGroupReceivesMessage()
    {
        var tableId      = Guid.NewGuid().ToString();
        var tableCh      = Channel.CreateUnbounded<GlobalChatMessage>();
        var globalOnlyCh = Channel.CreateUnbounded<GlobalChatMessage>();

        // _connection: joins table group (and its own global channel separately)
        _connection.On<GlobalChatMessage>("TableMessage", m => tableCh.Writer.TryWrite(m));
        _factory.Participants.Add(Guid.Parse(tableId), _userId);
        await _connection.InvokeAsync("JoinTable", tableId);

        // conn2: global only, not in any table group
        var conn2 = BuildConnection(Guid.NewGuid().ToString());
        conn2.On<GlobalChatMessage>("TableMessage", m => globalOnlyCh.Writer.TryWrite(m));
        await conn2.StartAsync();
        try
        {
            await conn2.InvokeAsync("JoinGlobal");

            var content = $"table-only-{Guid.NewGuid()}";
            await _connection.InvokeAsync("SendToTable", tableId, content);

            // Table member receives it.
            var msg = await WaitAsync(tableCh);
            msg.Content.Should().Be(content);

            // Global-only member must NOT receive a TableMessage.
            await Task.Delay(500);
            globalOnlyCh.Reader.TryRead(out _).Should().BeFalse("non-table member must not receive table messages");
        }
        finally
        {
            await conn2.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendToTable_EmptyTableId_ThrowsHubException()
    {
        var act = async () => await _connection.InvokeAsync("SendToTable", "", "hello");
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendToTable_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid().ToString());
        await guestConn.StartAsync();
        try
        {
            var act = async () => await guestConn.InvokeAsync("SendToTable", Guid.NewGuid().ToString(), "hello");
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendDirect_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid().ToString());
        await guestConn.StartAsync();
        try
        {
            var act = async () => await guestConn.InvokeAsync("SendDirect", Guid.NewGuid().ToString(), "hello");
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }

    // ── Connection tracking ───────────────────────────────────────────────────

    [Fact]
    public async Task OnConnected_RegistersConnectionInTracker()
    {
        var tracker = _factory.Services.GetRequiredService<IChatConnectionTracker>();

        // _connection was started in InitializeAsync; tracker should have it.
        var connId = tracker.GetConnectionId(_userId);
        connId.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task OnDisconnected_UnregistersConnectionFromTracker()
    {
        var userId  = Guid.NewGuid().ToString();
        var tracker = _factory.Services.GetRequiredService<IChatConnectionTracker>();

        var conn = BuildConnection(userId);
        await conn.StartAsync();
        // StartAsync returns once the handshake completes; OnConnectedAsync runs server-side
        // asynchronously, same as InitializeAsync's connection — give it the same grace period.
        await Task.Delay(100);

        tracker.GetConnectionId(userId).Should().NotBeNullOrEmpty("connected, should be registered");

        await conn.StopAsync();
        await conn.DisposeAsync();

        // Allow the server's OnDisconnectedAsync to complete.
        await Task.Delay(300);

        tracker.GetConnectionId(userId).Should().BeNull("disconnected, should be unregistered");
    }

    // ── Flood guard ───────────────────────────────────────────────────────────

    [Fact]
    public async Task HubInvocations_BurstingPastTheBudget_AreRejected()
    {
        await using var spammer = BuildConnection(Guid.NewGuid().ToString());
        await spammer.StartAsync();

        await spammer.InvokeAsync("LeaveGlobal"); // the first call of a fresh connection is always allowed

        var burst = async () =>
        {
            for (var i = 0; i < 50; i++)
                await spammer.InvokeAsync("LeaveGlobal");
        };

        await burst.Should().ThrowAsync<HubException>()
            .WithMessage($"*{Svara.Shared.Infrastructure.RateLimiting.HubRateLimitFilter.RejectionMessage}*");
    }

    // ── Friend table notifications ────────────────────────────────────────────

    [Theory]
    [InlineData("NotifyFriendCreatedTable")]
    [InlineData("NotifyFriendJoinedTable")]
    public async Task NotifyFriendTable_TableIdNotAGuid_IsRejected(string method)
    {
        var act = () => _connection.InvokeAsync(method, "<script>", "Маса", Array.Empty<string>());

        await act.Should().ThrowAsync<HubException>().WithMessage("*Невалидно ID на маса*");
    }

    [Theory]
    [InlineData("NotifyFriendCreatedTable")]
    [InlineData("NotifyFriendJoinedTable")]
    public async Task NotifyFriendTable_TableNameLongerThanGameAllows_IsRejected(string method)
    {
        var act = () => _connection.InvokeAsync(
            method, Guid.NewGuid().ToString(), new string('я', 41), Array.Empty<string>());

        await act.Should().ThrowAsync<HubException>().WithMessage("*40 знака*");
    }

    [Theory]
    [InlineData("NotifyFriendCreatedTable")]
    [InlineData("NotifyFriendJoinedTable")]
    public async Task NotifyFriendTable_ValidTable_IsAccepted(string method)
    {
        var act = () => _connection.InvokeAsync(
            method, Guid.NewGuid().ToString(), new string('я', 40), Array.Empty<string>());

        await act.Should().NotThrowAsync();
    }
}

using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Svara.Chat.Tests.Hubs;

public sealed class FriendshipHubTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection _connection = null!;
    private readonly string _userId = Guid.NewGuid().ToString();

    public FriendshipHubTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _connection = BuildConnection(_userId);
        await _connection.StartOnlineAsync(_factory);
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

    private async Task SeedAcceptedFriendshipAsync(string requesterId, string requesterName,
                                                   string addresseeId, string addresseeName)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var f = new Friendship(requesterId, requesterName, addresseeId);
        f.Accept(addresseeName);
        db.Friendships.Add(f);
        await db.SaveChangesAsync();
    }

    // ── SendFriendRequest — online recipient receives event ───────────────────

    [Fact]
    public async Task SendFriendRequest_RecipientOnline_ReceivesFriendRequestReceived()
    {
        var recipientId   = Guid.NewGuid().ToString();
        var requestCh     = Channel.CreateUnbounded<JsonElement>();
        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<JsonElement>("FriendRequestReceived", e => requestCh.Writer.TryWrite(e));

        await recipientConn.StartOnlineAsync(_factory);
        try
        {
            await _connection.InvokeAsync("SendFriendRequest", recipientId);

            var received = await WaitAsync(requestCh);
            received.GetProperty("requesterId").GetString().Should().Be(_userId);
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }

    // ── SendFriendRequest — guest cannot add friends ──────────────────────────

    [Fact]
    public async Task SendFriendRequest_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid().ToString());
        await guestConn.StartOnlineAsync(_factory);
        try
        {
            var act = async () => await guestConn.InvokeAsync("SendFriendRequest", Guid.NewGuid().ToString());
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }

    // ── SendFriendRequest — caller gets FriendRequestSent ─────────────────────

    [Fact]
    public async Task SendFriendRequest_RecipientOffline_PersistedToDb()
    {
        var offlineUserId = Guid.NewGuid().ToString();
        var sentCh = Channel.CreateUnbounded<Guid>();
        _connection.On<Guid>("FriendRequestSent", id => sentCh.Writer.TryWrite(id));

        await _connection.InvokeAsync("SendFriendRequest", offlineUserId);

        var requestId = await WaitAsync(sentCh);
        requestId.Should().NotBe(Guid.Empty);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var f = await db.Friendships.FindAsync(requestId);
        f.Should().NotBeNull("request must be persisted even when recipient is offline");
        f!.Status.Should().Be(FriendshipStatus.Pending);
    }

    // ── SendFriendRequest — to self → HubException ────────────────────────────

    [Fact]
    public async Task SendFriendRequest_ToSelf_ThrowsHubException()
    {
        var act = async () => await _connection.InvokeAsync("SendFriendRequest", _userId);

        await act.Should().ThrowAsync<HubException>()
            .WithMessage("*себе си*");
    }

    // ── SendFriendRequest — already pending → HubException ───────────────────

    [Fact]
    public async Task SendFriendRequest_AlreadyPending_ThrowsHubException()
    {
        var targetId = Guid.NewGuid().ToString();
        await _connection.InvokeAsync("SendFriendRequest", targetId);
        await Task.Delay(200);

        var act = async () => await _connection.InvokeAsync("SendFriendRequest", targetId);

        await act.Should().ThrowAsync<HubException>()
            .WithMessage("*покана*");
    }

    // ── AcceptFriendRequest — both parties receive event ─────────────────────

    [Fact]
    public async Task AcceptFriendRequest_Valid_BothReceiveFriendRequestAccepted()
    {
        var addresseeId   = Guid.NewGuid().ToString();
        var addresseeName = "Bob";
        var sentCh        = Channel.CreateUnbounded<Guid>();
        _connection.On<Guid>("FriendRequestSent", id => sentCh.Writer.TryWrite(id));

        await _connection.InvokeAsync("SendFriendRequest", addresseeId);
        var requestId = await WaitAsync(sentCh);

        var requesterAcceptedCh = Channel.CreateUnbounded<JsonElement>();
        _connection.On<JsonElement>("FriendRequestAccepted", e => requesterAcceptedCh.Writer.TryWrite(e));

        var addresseeAcceptedCh = Channel.CreateUnbounded<JsonElement>();
        var addresseeConn = BuildConnection(addresseeId, addresseeName);
        addresseeConn.On<JsonElement>("FriendRequestAccepted", e => addresseeAcceptedCh.Writer.TryWrite(e));
        await addresseeConn.StartOnlineAsync(_factory);
        try
        {
            await addresseeConn.InvokeAsync("AcceptFriendRequest", requestId);

            var requesterReceived = await WaitAsync(requesterAcceptedCh);
            requesterReceived.GetProperty("friendId").GetString().Should().Be(addresseeId);

            var addresseeReceived = await WaitAsync(addresseeAcceptedCh);
            addresseeReceived.GetProperty("friendId").GetString().Should().Be(_userId);
        }
        finally
        {
            await addresseeConn.DisposeAsync();
        }
    }

    // ── AcceptFriendRequest — wrong addressee → HubException ─────────────────

    [Fact]
    public async Task AcceptFriendRequest_WrongAddressee_ThrowsHubException()
    {
        var targetId = Guid.NewGuid().ToString();
        var sentCh   = Channel.CreateUnbounded<Guid>();
        _connection.On<Guid>("FriendRequestSent", id => sentCh.Writer.TryWrite(id));

        await _connection.InvokeAsync("SendFriendRequest", targetId);
        var requestId = await WaitAsync(sentCh);

        // A third user tries to accept — must fail.
        var thirdConn = BuildConnection(Guid.NewGuid().ToString());
        await thirdConn.StartOnlineAsync(_factory);
        try
        {
            var act = async () => await thirdConn.InvokeAsync("AcceptFriendRequest", requestId);
            await act.Should().ThrowAsync<HubException>();
        }
        finally
        {
            await thirdConn.DisposeAsync();
        }
    }

    // ── DeclineFriendRequest — only caller notified, requester is NOT ─────────

    [Fact]
    public async Task DeclineFriendRequest_Valid_OnlyCallerReceivesDeclinedEvent()
    {
        var addresseeId = Guid.NewGuid().ToString();
        var sentCh      = Channel.CreateUnbounded<Guid>();
        _connection.On<Guid>("FriendRequestSent", id => sentCh.Writer.TryWrite(id));

        await _connection.InvokeAsync("SendFriendRequest", addresseeId);
        var requestId = await WaitAsync(sentCh);

        // Requester registers for Declined — must NOT receive it.
        var requesterDeclinedCh = Channel.CreateUnbounded<Guid>();
        _connection.On<Guid>("FriendRequestDeclined", id => requesterDeclinedCh.Writer.TryWrite(id));

        var addresseeDeclinedCh = Channel.CreateUnbounded<Guid>();
        var addresseeConn = BuildConnection(addresseeId, "Addressee");
        addresseeConn.On<Guid>("FriendRequestDeclined", id => addresseeDeclinedCh.Writer.TryWrite(id));
        await addresseeConn.StartOnlineAsync(_factory);
        try
        {
            await addresseeConn.InvokeAsync("DeclineFriendRequest", requestId);

            var addresseeReceived = await WaitAsync(addresseeDeclinedCh);
            addresseeReceived.Should().Be(requestId);

            await Task.Delay(300);
            requesterDeclinedCh.Reader.TryRead(out _).Should().BeFalse(
                "requester must NOT be notified of a silent decline");
        }
        finally
        {
            await addresseeConn.DisposeAsync();
        }
    }

    // ── RemoveFriend — both receive FriendRemoved ─────────────────────────────

    [Fact]
    public async Task RemoveFriend_Valid_BothReceiveFriendRemoved()
    {
        var friendId   = Guid.NewGuid().ToString();
        var friendName = "Carol";
        await SeedAcceptedFriendshipAsync(_userId, "Test User", friendId, friendName);

        var callerRemovedCh = Channel.CreateUnbounded<string>();
        _connection.On<string>("FriendRemoved", id => callerRemovedCh.Writer.TryWrite(id));

        var friendRemovedCh = Channel.CreateUnbounded<string>();
        var friendConn = BuildConnection(friendId, friendName);
        friendConn.On<string>("FriendRemoved", id => friendRemovedCh.Writer.TryWrite(id));
        await friendConn.StartOnlineAsync(_factory);
        try
        {
            await _connection.InvokeAsync("RemoveFriend", friendId);

            var callerReceived = await WaitAsync(callerRemovedCh);
            callerReceived.Should().Be(friendId);

            var friendReceived = await WaitAsync(friendRemovedCh);
            friendReceived.Should().Be(_userId);
        }
        finally
        {
            await friendConn.DisposeAsync();
        }
    }

    // ── InviteToTable — online friend receives TableInviteReceived ────────────

    [Fact]
    public async Task InviteToTable_FriendOnline_FriendReceivesTableInviteReceived()
    {
        var friendId   = Guid.NewGuid().ToString();
        var friendName = "Dave";
        await SeedAcceptedFriendshipAsync(_userId, "Test User", friendId, friendName);

        var inviteCh = Channel.CreateUnbounded<JsonElement>();
        var friendConn = BuildConnection(friendId, friendName);
        friendConn.On<JsonElement>("TableInviteReceived", e => inviteCh.Writer.TryWrite(e));
        await friendConn.StartOnlineAsync(_factory);
        try
        {
            var tableId = Guid.NewGuid().ToString();
            await _connection.InvokeAsync("InviteToTable", friendId, tableId);

            var received = await WaitAsync(inviteCh);
            received.GetProperty("fromUserId").GetString().Should().Be(_userId);
            received.GetProperty("tableId").GetString().Should().Be(tableId);
        }
        finally
        {
            await friendConn.DisposeAsync();
        }
    }

    // ── InviteToTable — offline friend → HubException ────────────────────────

    [Fact]
    public async Task InviteToTable_FriendOffline_ThrowsHubException()
    {
        var offlineFriendId = Guid.NewGuid().ToString();
        await SeedAcceptedFriendshipAsync(_userId, "Test User", offlineFriendId, "Offline");

        var act = async () => await _connection.InvokeAsync("InviteToTable", offlineFriendId, "table-xyz");

        await act.Should().ThrowAsync<HubException>()
            .WithMessage("*офлайн*");
    }

    // ── InviteToTable — guest cannot invite ───────────────────────────────────

    [Fact]
    public async Task InviteToTable_Guest_ThrowsHubException()
    {
        var guestConn = BuildGuestConnection(Guid.NewGuid().ToString());
        await guestConn.StartOnlineAsync(_factory);
        try
        {
            var act = async () => await guestConn.InvokeAsync(
                "InviteToTable", Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            await act.Should().ThrowAsync<HubException>().WithMessage("*Гост*");
        }
        finally
        {
            await guestConn.DisposeAsync();
        }
    }
}

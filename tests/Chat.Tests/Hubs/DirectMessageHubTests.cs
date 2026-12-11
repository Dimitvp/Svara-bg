using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Svara.Chat.Tests.Hubs;

public sealed class DirectMessageHubTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection _connection = null!;
    private readonly string _userId = Guid.NewGuid().ToString();

    public DirectMessageHubTests(TestWebApplicationFactory factory)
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

    private static async Task<T> WaitAsync<T>(Channel<T> channel, int timeoutSeconds = 5)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try   { return await channel.Reader.ReadAsync(cts.Token); }
        catch (OperationCanceledException) { throw new TimeoutException($"Timed out waiting for {typeof(T).Name}."); }
    }

    private async Task SeedBlockAsync(string blockerId, string blockedId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        db.BlockedUsers.Add(new BlockedUser(blockerId, blockedId));
        await db.SaveChangesAsync();
    }

    private async Task<DirectMessage?> FindMessageInDbAsync(string fromUserId, string content)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.DirectMessages
            .FirstOrDefaultAsync(m => m.FromUserId == fromUserId && m.Content == content);
    }

    // ── SendDirect ────────────────────────────────────────────────────────────

    [Fact]
    public async Task SendDirect_RecipientOnline_ReceivesMessage()
    {
        var recipientId = Guid.NewGuid().ToString();
        var recipientCh = Channel.CreateUnbounded<DirectMessageDto>();

        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<DirectMessageDto>("DirectMessage", m => recipientCh.Writer.TryWrite(m));

        await recipientConn.StartOnlineAsync(_factory);
        try
        {
            var content = $"hello-{Guid.NewGuid()}";
            await _connection.InvokeAsync("SendDirect", recipientId, content);

            var received = await WaitAsync(recipientCh);
            received.Content.Should().Be(content);
            received.FromUserId.Should().Be(_userId);
            received.ToUserId.Should().Be(recipientId);
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendDirect_RecipientOffline_MessageSavedToDb()
    {
        var offlineUserId = Guid.NewGuid().ToString();
        var content       = $"offline-{Guid.NewGuid()}";

        // No connection for offlineUserId — they are offline.
        await _connection.InvokeAsync("SendDirect", offlineUserId, content);

        // Allow the hub method to complete.
        await Task.Delay(200);

        var saved = await FindMessageInDbAsync(_userId, content);
        saved.Should().NotBeNull("message must be persisted even when recipient is offline");
        saved!.ToUserId.Should().Be(offlineUserId);
    }

    [Fact]
    public async Task SendDirect_OnReconnect_UnreadCountSent()
    {
        var recipientId = Guid.NewGuid().ToString();

        // Send a DM to recipient while they are offline.
        await _connection.InvokeAsync("SendDirect", recipientId, $"unread-{Guid.NewGuid()}");
        await Task.Delay(200);

        // Recipient connects — should receive UnreadCountUpdated.
        var unreadCh      = Channel.CreateUnbounded<int>();
        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<int>("UnreadCountUpdated", count => unreadCh.Writer.TryWrite(count));

        await recipientConn.StartOnlineAsync(_factory);
        try
        {
            var count = await WaitAsync(unreadCh);
            count.Should().BeGreaterThan(0);
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendDirect_ToSelf_ThrowsHubException()
    {
        var act = async () => await _connection.InvokeAsync("SendDirect", _userId, "hi");
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendDirect_EmptyContent_ThrowsHubException()
    {
        var act = async () => await _connection.InvokeAsync("SendDirect", Guid.NewGuid().ToString(), "");
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendDirect_TooLongContent_ThrowsHubException()
    {
        var act = async () => await _connection.InvokeAsync("SendDirect", Guid.NewGuid().ToString(), new string('x', 1001));
        await act.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task SendDirect_Blocked_SilentlyDropped()
    {
        var recipientId = Guid.NewGuid().ToString();
        await SeedBlockAsync(recipientId, _userId); // recipient blocked the sender

        var recipientCh   = Channel.CreateUnbounded<DirectMessageDto>();
        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<DirectMessageDto>("DirectMessage", m => recipientCh.Writer.TryWrite(m));

        await recipientConn.StartOnlineAsync(_factory);
        try
        {
            // No exception — block is silent.
            await _connection.InvokeAsync("SendDirect", recipientId, "blocked content");

            await Task.Delay(500);
            recipientCh.Reader.TryRead(out _).Should().BeFalse("blocked message must not be delivered");
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendDirect_BlockedReverse_SilentlyDropped()
    {
        var recipientId = Guid.NewGuid().ToString();
        await SeedBlockAsync(_userId, recipientId); // sender blocked the recipient

        var recipientCh   = Channel.CreateUnbounded<DirectMessageDto>();
        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<DirectMessageDto>("DirectMessage", m => recipientCh.Writer.TryWrite(m));

        await recipientConn.StartOnlineAsync(_factory);
        try
        {
            await _connection.InvokeAsync("SendDirect", recipientId, "blocked reverse");

            await Task.Delay(500);
            recipientCh.Reader.TryRead(out _).Should().BeFalse("message must be silently dropped in both block directions");
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }

    [Fact]
    public async Task SendDirect_SenderReceivesOwnMessage()
    {
        var callerCh    = Channel.CreateUnbounded<DirectMessageDto>();
        var recipientId = Guid.NewGuid().ToString();

        _connection.On<DirectMessageDto>("DirectMessage", m => callerCh.Writer.TryWrite(m));

        var content = $"echo-{Guid.NewGuid()}";
        await _connection.InvokeAsync("SendDirect", recipientId, content);

        var echo = await WaitAsync(callerCh);
        echo.Content.Should().Be(content);
        echo.FromUserId.Should().Be(_userId);
    }

    // ── LoadDirectHistory ─────────────────────────────────────────────────────

    [Fact]
    public async Task LoadDirectHistory_ReturnsPaginatedMessages()
    {
        var otherUserId = Guid.NewGuid().ToString();

        // Seed 5 messages directly into DB (simulate prior conversation).
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
            for (var i = 0; i < 5; i++)
            {
                db.DirectMessages.Add(new DirectMessage(
                    _userId, "Test User", otherUserId, $"msg-{i}"));
                await Task.Delay(1); // ensure distinct SentAt values
            }
            await db.SaveChangesAsync();
        }

        var historyCh = Channel.CreateUnbounded<DirectMessagePageDto>();
        _connection.On<DirectMessagePageDto>("DirectHistory", dto => historyCh.Writer.TryWrite(dto));

        await _connection.InvokeAsync("LoadDirectHistory", otherUserId, null, null, 3);

        var page = await WaitAsync(historyCh);
        page.Messages.Count.Should().Be(3);
        page.NextCursor.Should().NotBeNullOrEmpty("there are more messages after the first page");
    }

    [Fact]
    public async Task LoadDirectHistory_LastPage_NullCursor()
    {
        var otherUserId = Guid.NewGuid().ToString();

        // Seed only 2 messages — requesting 10 per page → no next cursor.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
            db.DirectMessages.Add(new DirectMessage(_userId, "Test User", otherUserId, "msg-a"));
            db.DirectMessages.Add(new DirectMessage(_userId, "Test User", otherUserId, "msg-b"));
            await db.SaveChangesAsync();
        }

        var historyCh = Channel.CreateUnbounded<DirectMessagePageDto>();
        _connection.On<DirectMessagePageDto>("DirectHistory", dto => historyCh.Writer.TryWrite(dto));

        await _connection.InvokeAsync("LoadDirectHistory", otherUserId, null, null, 10);

        var page = await WaitAsync(historyCh);
        page.NextCursor.Should().BeNull("fewer messages than page size means no next page");
    }

    [Fact]
    public async Task LoadDirectHistory_LimitClamped()
    {
        var otherUserId = Guid.NewGuid().ToString();

        // Seed 60 messages to prove the clamp works.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
            for (var i = 0; i < 60; i++)
                db.DirectMessages.Add(new DirectMessage(_userId, "Test User", otherUserId, $"clamp-{i}"));
            await db.SaveChangesAsync();
        }

        var historyCh = Channel.CreateUnbounded<DirectMessagePageDto>();
        _connection.On<DirectMessagePageDto>("DirectHistory", dto => historyCh.Writer.TryWrite(dto));

        // Request 100 — should be clamped to 50.
        await _connection.InvokeAsync("LoadDirectHistory", otherUserId, null, null, 100);

        var page = await WaitAsync(historyCh);
        page.Messages.Count.Should().Be(50, "limit is clamped to 50 regardless of what is passed");
    }
}

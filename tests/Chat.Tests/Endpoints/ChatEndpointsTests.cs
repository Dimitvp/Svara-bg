using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Helpers;
using Svara.Chat.Application.Services;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using System.Net;
using System.Net.Http.Json;

namespace Svara.Chat.Tests.Endpoints;

public sealed class ChatEndpointsTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly string _userId = Guid.NewGuid().ToString();

    public ChatEndpointsTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client  = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-User-Id",   _userId);
        _client.DefaultRequestHeaders.Add("X-Test-User-Name", "Test User");
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private async Task SeedMessageAsync(string fromUserId, string fromUserName, string toUserId, string content,
        bool isRead = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var msg = new DirectMessage(fromUserId, fromUserName, toUserId, content);
        db.DirectMessages.Add(msg);
        await db.SaveChangesAsync();
        return;
    }

    private async Task<DirectMessage?> FindMessageAsync(string fromUserId, string content)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.DirectMessages.FirstOrDefaultAsync(
            m => m.FromUserId == fromUserId && m.Content == content);
    }

    // ── GET /global-messages ─────────────────────────────────────────────────

    [Fact]
    public async Task GetGlobalMessages_Returns200_WithMessages()
    {
        var buffer = _factory.Services.GetRequiredService<IGlobalMessageBuffer>();
        await buffer.AddAsync(new GlobalChatMessage
        {
            MessageId  = Guid.NewGuid(),
            SenderId   = _userId,
            SenderName = "Test User",
            Content    = $"global-rest-{Guid.NewGuid()}",
            SentAt     = DateTimeOffset.UtcNow,
            Channel    = ChatChannel.Global,
        });

        var response = await _client.GetAsync("/global-messages");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<GlobalMessagesResponse>();
        body!.Messages.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetGlobalMessages_LimitClamped_Returns100Max()
    {
        var buffer = _factory.Services.GetRequiredService<IGlobalMessageBuffer>();
        for (var i = 0; i < 5; i++)
            await buffer.AddAsync(new GlobalChatMessage
            {
                MessageId  = Guid.NewGuid(),
                SenderId   = _userId,
                SenderName = "Test User",
                Content    = $"clamp-msg-{i}",
                SentAt     = DateTimeOffset.UtcNow,
                Channel    = ChatChannel.Global,
            });

        // limit=999 must be clamped to 100
        var response = await _client.GetAsync("/global-messages?limit=999");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<GlobalMessagesResponse>();
        body!.Messages.Count.Should().BeLessOrEqualTo(100);
    }

    // ── GET /direct-messages/conversations ───────────────────────────────────

    [Fact]
    public async Task GetConversations_NoMessages_ReturnsEmptyList()
    {
        // Fresh user with no messages.
        var freshUserId = Guid.NewGuid().ToString();
        using var freshClient = _factory.CreateClient();
        freshClient.DefaultRequestHeaders.Add("X-Test-User-Id", freshUserId);

        var response = await freshClient.GetAsync("/direct-messages/conversations");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ConversationsResponse>();
        body!.Conversations.Should().BeEmpty();
    }

    [Fact]
    public async Task GetConversations_WithMessages_ReturnsSortedByDate()
    {
        var otherA = Guid.NewGuid().ToString();
        var otherB = Guid.NewGuid().ToString();

        // Seed: message from A (older), then message from B (newer).
        await SeedMessageAsync(otherA, "User A", _userId, "from-A");
        await Task.Delay(2);
        await SeedMessageAsync(otherB, "User B", _userId, "from-B");

        var response = await _client.GetAsync("/direct-messages/conversations");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<ConversationsResponse>();
        body!.Conversations.Should().HaveCountGreaterOrEqualTo(2);
        // Newest first — B should appear before A.
        var ids = body.Conversations.Select(c => c.OtherUserId).ToList();
        ids.IndexOf(otherB).Should().BeLessThan(ids.IndexOf(otherA));
    }

    // ── GET /direct-messages/{otherUserId} ───────────────────────────────────

    [Fact]
    public async Task GetDirectMessages_ValidRequest_ReturnsMessages()
    {
        var partnerId = Guid.NewGuid().ToString();
        await SeedMessageAsync(_userId, "Test User", partnerId, "hello");
        await SeedMessageAsync(partnerId, "Partner", _userId, "hi back");

        var response = await _client.GetAsync($"/direct-messages/{partnerId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<DirectMessagePageDto>();
        body!.Messages.Should().HaveCount(2);
        // Newest first.
        body.Messages[0].Content.Should().Be("hi back");
    }

    [Fact]
    public async Task GetDirectMessages_WithCursor_ReturnsNextPage()
    {
        var partnerId = Guid.NewGuid().ToString();
        // Seed 4 messages to verify cursor navigation with limit=2.
        for (var i = 0; i < 4; i++)
        {
            await SeedMessageAsync(_userId, "Test User", partnerId, $"page-msg-{i}");
            await Task.Delay(1);
        }

        // First page.
        var page1 = await _client.GetAsync($"/direct-messages/{partnerId}?limit=2");
        page1.StatusCode.Should().Be(HttpStatusCode.OK);
        var page1Body = await page1.Content.ReadFromJsonAsync<DirectMessagePageDto>();
        page1Body!.NextCursor.Should().NotBeNull();

        // Second page using the cursor.
        var page2 = await _client.GetAsync(
            $"/direct-messages/{partnerId}?limit=2&cursor={Uri.EscapeDataString(page1Body.NextCursor!)}");
        page2.StatusCode.Should().Be(HttpStatusCode.OK);
        var page2Body = await page2.Content.ReadFromJsonAsync<DirectMessagePageDto>();
        page2Body!.Messages.Should().HaveCount(2);
        // Pages must not overlap.
        var p1Ids = page1Body.Messages.Select(m => m.MessageId).ToHashSet();
        page2Body.Messages.Should().NotContain(m => p1Ids.Contains(m.MessageId));
    }

    [Fact]
    public async Task GetDirectMessages_LastPage_NullCursor()
    {
        var partnerId = Guid.NewGuid().ToString();
        await SeedMessageAsync(_userId, "Test User", partnerId, "only-one");

        var response = await _client.GetAsync($"/direct-messages/{partnerId}?limit=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<DirectMessagePageDto>();
        body!.NextCursor.Should().BeNull("fewer messages than page size means no next page");
    }

    [Fact]
    public async Task GetDirectMessages_SameUserAsOther_Returns400()
    {
        var response = await _client.GetAsync($"/direct-messages/{_userId}");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── POST /direct-messages/{otherUserId}/read ─────────────────────────────

    [Fact]
    public async Task MarkRead_UpdatesIsReadInDb()
    {
        var senderId = Guid.NewGuid().ToString();
        await SeedMessageAsync(senderId, "Sender", _userId, "unread-msg");

        var response = await _client.PostAsync($"/direct-messages/{senderId}/read", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var msg = await FindMessageAsync(senderId, "unread-msg");
        msg!.IsRead.Should().BeTrue("MarkRead must update IsRead in DB");
    }

    [Fact]
    public async Task MarkRead_ReturnsRemainingCount()
    {
        var senderA = Guid.NewGuid().ToString();
        var senderB = Guid.NewGuid().ToString();

        // Two unread messages: one from A, one from B.
        await SeedMessageAsync(senderA, "A", _userId, "msg-from-a");
        await SeedMessageAsync(senderB, "B", _userId, "msg-from-b");

        // Mark only A's messages as read.
        var response = await _client.PostAsync($"/direct-messages/{senderA}/read", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<MarkReadResponse>();
        // senderB's message is still unread.
        body!.RemainingUnreadCount.Should().Be(1);
    }

    // ── GET /direct-messages/{otherUserId}/unread-count ──────────────────────

    [Fact]
    public async Task GetUnreadCount_ReturnsCorrectCount()
    {
        var senderId = Guid.NewGuid().ToString();
        await SeedMessageAsync(senderId, "Sender", _userId, "unread-1");
        await SeedMessageAsync(senderId, "Sender", _userId, "unread-2");

        var response = await _client.GetAsync($"/direct-messages/{senderId}/unread-count");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<UnreadCountResponse>();
        body!.UnreadCount.Should().Be(2);
    }

    // ── GET /users/{userId}/card ──────────────────────────────────────────────

    [Fact]
    public async Task GetPlayerCard_StatsSnapshotUnavailable_NeverLeaksRawUserId()
    {
        // The test host has no reachable Stats service, so the internal snapshot
        // call always fails and GetPlayerCard falls back to a placeholder. It
        // must never fall back to the raw userId (regression: was shown to other
        // players in the chat player-card popup instead of a name).
        var otherUserId = Guid.NewGuid().ToString();

        var response = await _client.GetAsync($"/users/{otherUserId}/card");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var card = await response.Content.ReadFromJsonAsync<PlayerCardDto>();
        card!.DisplayName.Should().NotBe(otherUserId);
        card.DisplayName.Should().NotBeNullOrWhiteSpace();
    }
}

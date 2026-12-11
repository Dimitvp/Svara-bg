using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Services;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using System.Net;
using System.Net.Http.Json;

namespace Svara.Chat.Tests.Endpoints;

public sealed class ModerationEndpointsTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly HttpClient _adminClient;
    private readonly string _userId = Guid.NewGuid().ToString();

    public ModerationEndpointsTests(TestWebApplicationFactory factory)
    {
        _factory = factory;

        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-User-Id",   _userId);
        _client.DefaultRequestHeaders.Add("X-Test-User-Name", "Test User");

        _adminClient = factory.CreateClient();
        _adminClient.DefaultRequestHeaders.Add("X-Test-User-Id",   Guid.NewGuid().ToString());
        _adminClient.DefaultRequestHeaders.Add("X-Test-User-Name", "Admin User");
        _adminClient.DefaultRequestHeaders.Add("X-Test-User-Role", "Admin");
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private async Task SeedBlockAsync(string blockerId, string blockedId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        if (!await db.BlockedUsers.AnyAsync(b => b.BlockerId == blockerId && b.BlockedId == blockedId))
        {
            db.BlockedUsers.Add(new BlockedUser(blockerId, blockedId));
            await db.SaveChangesAsync();
        }
    }

    private async Task<MessageReport> SeedReportAsync(string reporterId, Guid messageId, string reason = "Test reason")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var report = new MessageReport(reporterId, messageId, reason);
        db.MessageReports.Add(report);
        await db.SaveChangesAsync();
        return report;
    }

    private async Task<bool> BlockExistsAsync(string blockerId, string blockedId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.BlockedUsers.AnyAsync(b => b.BlockerId == blockerId && b.BlockedId == blockedId);
    }

    private async Task<MessageReport?> FindReportAsync(Guid reportId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.MessageReports.FindAsync(reportId);
    }

    // ── POST /users/{userId}/block ────────────────────────────────────────────

    [Fact]
    public async Task BlockUser_ValidRequest_Returns204()
    {
        var targetId = Guid.NewGuid().ToString();

        var response = await _client.PostAsync($"/users/{targetId}/block", null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await BlockExistsAsync(_userId, targetId)).Should().BeTrue("block record must be persisted in DB");
    }

    [Fact]
    public async Task BlockUser_Self_Returns400()
    {
        var response = await _client.PostAsync($"/users/{_userId}/block", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BlockUser_AlreadyBlocked_Returns409()
    {
        var targetId = Guid.NewGuid().ToString();
        await SeedBlockAsync(_userId, targetId);

        var response = await _client.PostAsync($"/users/{targetId}/block", null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    // ── DELETE /users/{userId}/block ──────────────────────────────────────────

    [Fact]
    public async Task UnblockUser_Existing_Returns204()
    {
        var targetId = Guid.NewGuid().ToString();
        await SeedBlockAsync(_userId, targetId);

        var response = await _client.DeleteAsync($"/users/{targetId}/block");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await BlockExistsAsync(_userId, targetId)).Should().BeFalse("block record must be removed from DB");
    }

    [Fact]
    public async Task UnblockUser_NotBlocked_Returns404()
    {
        var targetId = Guid.NewGuid().ToString();

        var response = await _client.DeleteAsync($"/users/{targetId}/block");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── GET /users/blocked ────────────────────────────────────────────────────

    [Fact]
    public async Task GetBlockedUsers_ReturnsBlockList()
    {
        var freshUserId = Guid.NewGuid().ToString();
        var targetA     = Guid.NewGuid().ToString();
        var targetB     = Guid.NewGuid().ToString();

        using var freshClient = _factory.CreateClient();
        freshClient.DefaultRequestHeaders.Add("X-Test-User-Id", freshUserId);

        await SeedBlockAsync(freshUserId, targetA);
        await SeedBlockAsync(freshUserId, targetB);

        var response = await freshClient.GetAsync("/users/blocked");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<BlockedUsersResponse>();
        body!.BlockedUsers.Select(b => b.BlockedUserId).Should().Contain([targetA, targetB]);
    }

    // ── POST /messages/{messageId}/report ─────────────────────────────────────

    [Fact]
    public async Task ReportMessage_ValidRequest_Returns204()
    {
        var messageId = Guid.NewGuid();
        var payload   = new ReportMessageRequest { Reason = "Обидно съдържание" };

        var response = await _client.PostAsJsonAsync($"/messages/{messageId}/report", payload);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        (await db.MessageReports.AnyAsync(r => r.ReporterId == _userId && r.MessageId == messageId))
            .Should().BeTrue("report must be persisted in DB");
    }

    [Fact]
    public async Task ReportMessage_EmptyReason_Returns400()
    {
        var messageId = Guid.NewGuid();
        var payload   = new ReportMessageRequest { Reason = "" };

        var response = await _client.PostAsJsonAsync($"/messages/{messageId}/report", payload);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReportMessage_Duplicate_Returns409()
    {
        var messageId = Guid.NewGuid();
        await SeedReportAsync(_userId, messageId, "First report");

        var payload  = new ReportMessageRequest { Reason = "Duplicate" };
        var response = await _client.PostAsJsonAsync($"/messages/{messageId}/report", payload);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    // ── GET /admin/reports ────────────────────────────────────────────────────

    [Fact]
    public async Task GetAdminReports_AsAdmin_Returns200()
    {
        var messageId  = Guid.NewGuid();
        var reporterId = Guid.NewGuid().ToString();
        await SeedReportAsync(reporterId, messageId, "Admin test report");

        var response = await _adminClient.GetAsync("/admin/reports");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AdminReportsResponse>();
        body!.Reports.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetAdminReports_AsNonAdmin_Returns403()
    {
        var response = await _client.GetAsync("/admin/reports");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── POST /admin/reports/{reportId}/review ─────────────────────────────────

    [Fact]
    public async Task ReviewReport_AsAdmin_MarksReviewed()
    {
        var messageId = Guid.NewGuid();
        var report    = await SeedReportAsync(Guid.NewGuid().ToString(), messageId, "Review me");

        var response = await _adminClient.PostAsync($"/admin/reports/{report.Id}/review", null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var updated = await FindReportAsync(report.Id);
        updated!.IsReviewed.Should().BeTrue("MarkReviewed must set IsReviewed = true in DB");
    }

    // ── GET /admin/global-messages ────────────────────────────────────────────

    [Fact]
    public async Task GetAdminGlobalMessages_AsAdmin_Returns200()
    {
        var buffer = _factory.Services.GetRequiredService<IGlobalMessageBuffer>();
        await buffer.AddAsync(new GlobalChatMessage
        {
            MessageId  = Guid.NewGuid(),
            SenderId   = _userId,
            SenderName = "Test User",
            Content    = $"admin-global-{Guid.NewGuid()}",
            SentAt     = DateTimeOffset.UtcNow,
            Channel    = ChatChannel.Global,
        });

        var response = await _adminClient.GetAsync("/admin/global-messages");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<GlobalMessagesResponse>();
        body!.Messages.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetAdminGlobalMessages_AsNonAdmin_Returns403()
    {
        var response = await _client.GetAsync("/admin/global-messages");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}

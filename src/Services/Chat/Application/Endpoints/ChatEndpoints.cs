using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Helpers;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Application.Services;
using Svara.Chat.Domain;
using Svara.Chat.Hubs;
using Svara.Shared.Infrastructure.Security;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Threading;

namespace Svara.Chat.Application.Endpoints;

internal static class ChatEndpoints
{
    internal static WebApplication MapChatEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/").RequireAuthorization();

        // Chat history
        group.MapGet("/global-messages",                              GetGlobalMessages);
        group.MapGet("/direct-messages/conversations",               GetConversations);
        group.MapGet("/direct-messages/{otherUserId}",               GetDirectMessages);
        group.MapPost("/direct-messages/{otherUserId}/read",         MarkRead);
        group.MapGet("/direct-messages/{otherUserId}/unread-count",  GetUnreadCount);

        // Player card
        group.MapGet("/users/{userId}/card", GetPlayerCard);

        // Block management
        group.MapPost("/users/{userId}/block",   BlockUser);
        group.MapDelete("/users/{userId}/block", UnblockUser);
        group.MapGet("/users/blocked",           GetBlockedUsers);

        // Reports
        group.MapPost("/messages/{messageId}/report", ReportMessage);

        // Friends
        group.MapGet("/friends",          GetFriends);
        group.MapGet("/friends/requests", GetFriendRequests);
        group.MapGet("/friends/count",    GetFriendCount);

        // Admin — role-gated
        var adminGroup = group.MapGroup("/admin")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

        adminGroup.MapGet("/reports",                    GetAdminReports);
        adminGroup.MapPost("/reports/{reportId}/review", ReviewReport);
        adminGroup.MapGet("/global-messages",            GetAdminGlobalMessages);

        // Service-to-service — no user JWT; gated by the shared X-Internal-Key header. Used by
        // Identity to notify a player when an admin action (ban, chip adjustment) affects them.
        var internalGroup = app.MapGroup("/api/internal")
            .RequireInternalApiKey("Chat:InternalApiKey");
        internalGroup.MapPost("/system-messages", SendSystemMessage);

        return app;
    }

    // ── POST /api/internal/system-messages ───────────────────────────────────

    private static async Task<IResult> SendSystemMessage(
        SendSystemMessageRequest body,
        IDirectMessageRepository repo,
        IChatConnectionTracker tracker,
        IHubContext<ChatHub> hub,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(body.ToUserId) || string.IsNullOrWhiteSpace(body.Content))
            return Results.BadRequest(new ProblemDetails
            {
                Title  = "Невалидна заявка.",
                Detail = "ToUserId и Content са задължителни.",
                Status = 400,
            });

        var entity = new DirectMessage(SystemSender.UserId, SystemSender.DisplayName, body.ToUserId, body.Content);
        await repo.SaveAsync(entity, ct);

        var dto = ToDmDto(entity);
        var recipientConnId = tracker.GetConnectionId(body.ToUserId);
        if (recipientConnId is not null)
            await hub.Clients.Client(recipientConnId).SendAsync("DirectMessage", dto, ct);

        return Results.NoContent();
    }

    // ── GET /global-messages ─────────────────────────────────────────────────

    private static async Task<IResult> GetGlobalMessages(
        IGlobalMessageBuffer buffer,
        [FromQuery] int limit    = 100,
        CancellationToken ct     = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        var messages = await buffer.GetRecentAsync(limit);
        return Results.Ok(new GlobalMessagesResponse { Messages = messages });
    }

    // ── GET /direct-messages/conversations ───────────────────────────────────

    private static async Task<IResult> GetConversations(
        ClaimsPrincipal user,
        IDirectMessageRepository repo,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        var conversations = await repo.GetConversationsAsync(userId, ct);
        return Results.Ok(new ConversationsResponse { Conversations = conversations });
    }

    // ── GET /direct-messages/{otherUserId} ───────────────────────────────────

    private static async Task<IResult> GetDirectMessages(
        string otherUserId,
        ClaimsPrincipal user,
        IDirectMessageRepository repo,
        [FromQuery] string? cursor = null,
        [FromQuery] int limit      = 30,
        CancellationToken ct       = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        if (string.IsNullOrWhiteSpace(otherUserId) || otherUserId == userId)
            return Results.BadRequest(new ProblemDetails
            {
                Title  = "Invalid request.",
                Detail = "otherUserId must be a non-empty value different from the caller.",
                Status = 400,
            });

        limit = Math.Clamp(limit, 1, 50);

        DateTimeOffset? beforeSentAt = null;
        Guid?           beforeId     = null;

        if (!string.IsNullOrEmpty(cursor) && ChatCursorHelper.TryDecode(cursor, out var decodedAt, out var decodedId))
        {
            beforeSentAt = decodedAt;
            beforeId     = decodedId;
        }

        var messages = await repo.GetConversationAsync(userId, otherUserId, beforeSentAt, beforeId, limit + 1, ct);

        var hasMore    = messages.Count > limit;
        var page       = hasMore ? messages.Take(limit).ToList() : messages.ToList();
        var nextCursor = hasMore ? ChatCursorHelper.Encode(page[^1].SentAt, page[^1].Id) : null;

        return Results.Ok(new DirectMessagePageDto
        {
            Messages   = page.Select(ToDmDto).ToList(),
            NextCursor = nextCursor,
        });
    }

    // ── POST /direct-messages/{otherUserId}/read ─────────────────────────────

    private static async Task<IResult> MarkRead(
        string otherUserId,
        ClaimsPrincipal user,
        IDirectMessageRepository repo,
        IChatConnectionTracker tracker,
        IHubContext<ChatHub> hub,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        await repo.MarkReadAsync(otherUserId, userId, ct);

        var remaining = await repo.GetUnreadCountAsync(userId, ct);

        var senderConnId = tracker.GetConnectionId(otherUserId);
        if (senderConnId is not null)
            await hub.Clients.Client(senderConnId).SendAsync("MessagesRead", userId, ct);

        return Results.Ok(new MarkReadResponse { RemainingUnreadCount = remaining });
    }

    // ── GET /direct-messages/{otherUserId}/unread-count ──────────────────────

    private static async Task<IResult> GetUnreadCount(
        string otherUserId,
        ClaimsPrincipal user,
        IDirectMessageRepository repo,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        var count = await repo.GetConversationUnreadCountAsync(userId, otherUserId, ct);
        return Results.Ok(new UnreadCountResponse { UnreadCount = count });
    }

    // ── GET /users/{userId}/card ──────────────────────────────────────────────

    private static async Task<IResult> GetPlayerCard(
        string userId,
        ClaimsPrincipal user,
        IFriendshipRepository friendshipRepo,
        IChatConnectionTracker tracker,
        IHttpClientFactory httpClientFactory,
        CancellationToken ct = default)
    {
        var callerId = GetUserId(user);
        if (callerId is null) return Results.Unauthorized();

        // Friendship status from caller's perspective
        var friendship = await friendshipRepo.FindAsync(callerId, userId, ct);

        string friendshipStatus;
        string? friendRequestId = null;

        if (friendship is null)
        {
            friendshipStatus = "none";
        }
        else if (friendship.Status == FriendshipStatus.Accepted)
        {
            friendshipStatus = "friends";
            friendRequestId  = friendship.Id.ToString();
        }
        else if (friendship.Status == FriendshipStatus.Pending)
        {
            friendshipStatus = friendship.RequesterId == callerId ? "pending_sent" : "pending_received";
            friendRequestId  = friendship.Id.ToString();
        }
        else
        {
            friendshipStatus = "none";
        }

        // Stats snapshot — best-effort; return zeros on failure
        var statsClient = httpClientFactory.CreateClient("stats");
        PlayerSnapshotResponse? snapshot = null;
        try
        {
            snapshot = await statsClient.GetFromJsonAsync<PlayerSnapshotResponse>(
                $"/api/internal/players/{userId}/snapshot", ct);
        }
        catch { /* Stats service may be unavailable */ }

        return Results.Ok(new PlayerCardDto(
            UserId:           userId,
            // Never fall back to the raw userId: it must never be shown to another
            // player. Stats may not have a row yet for a brand-new player who hasn't
            // completed a round; "Играч" is a safe placeholder until it does.
            DisplayName:      snapshot?.DisplayName ?? "Играч",
            IsOnline:         tracker.IsOnline(userId),
            FriendshipStatus: friendshipStatus,
            FriendRequestId:  friendRequestId,
            NetChips:         snapshot?.NetChips    ?? 0m,
            TotalWins:        snapshot?.TotalWins   ?? 0,
            TotalRounds:      snapshot?.TotalRounds ?? 0));
    }

    private sealed record PlayerSnapshotResponse(
        string  DisplayName,
        decimal NetChips,
        int     TotalWins,
        int     TotalRounds);

    // ── POST /users/{userId}/block ────────────────────────────────────────────

    private static async Task<IResult> BlockUser(
        string userId,
        ClaimsPrincipal user,
        IBlockRepository blockRepo,
        CancellationToken ct = default)
    {
        var callerId = GetUserId(user);
        if (callerId is null) return Results.Unauthorized();

        if (userId == callerId)
            return Results.BadRequest(new ProblemDetails
            {
                Title  = "Невалидна заявка.",
                Detail = "Не можете да блокирате себе си.",
                Status = 400,
            });

        if (await blockRepo.IsBlockedAsync(callerId, userId, ct))
            return Results.Conflict(new ProblemDetails
            {
                Title  = "Вече блокиран.",
                Detail = "Потребителят вече е блокиран.",
                Status = 409,
            });

        await blockRepo.BlockAsync(callerId, userId, ct);
        return Results.NoContent();
    }

    // ── DELETE /users/{userId}/block ──────────────────────────────────────────

    private static async Task<IResult> UnblockUser(
        string userId,
        ClaimsPrincipal user,
        IBlockRepository blockRepo,
        CancellationToken ct = default)
    {
        var callerId = GetUserId(user);
        if (callerId is null) return Results.Unauthorized();

        var removed = await blockRepo.UnblockAsync(callerId, userId, ct);
        if (!removed)
            return Results.NotFound(new ProblemDetails
            {
                Title  = "Не е намерен.",
                Detail = "Няма активен блок за този потребител.",
                Status = 404,
            });

        return Results.NoContent();
    }

    // ── GET /users/blocked ────────────────────────────────────────────────────

    private static async Task<IResult> GetBlockedUsers(
        ClaimsPrincipal user,
        IBlockRepository blockRepo,
        CancellationToken ct = default)
    {
        var callerId = GetUserId(user);
        if (callerId is null) return Results.Unauthorized();

        var list = await blockRepo.GetBlockedByAsync(callerId, ct);
        return Results.Ok(new BlockedUsersResponse { BlockedUsers = list });
    }

    // ── POST /messages/{messageId}/report ─────────────────────────────────────

    private static async Task<IResult> ReportMessage(
        Guid messageId,
        ReportMessageRequest body,
        ClaimsPrincipal user,
        IReportRepository reportRepo,
        CancellationToken ct = default)
    {
        var callerId = GetUserId(user);
        if (callerId is null) return Results.Unauthorized();

        if (string.IsNullOrWhiteSpace(body.Reason))
            return Results.BadRequest(new ProblemDetails
            {
                Title  = "Невалидна заявка.",
                Detail = "Причината не може да е празна.",
                Status = 400,
            });

        if (body.Reason.Length > 500)
            return Results.BadRequest(new ProblemDetails
            {
                Title  = "Невалидна заявка.",
                Detail = "Причината не може да надвишава 500 знака.",
                Status = 400,
            });

        if (await reportRepo.ExistsAsync(callerId, messageId, ct))
            return Results.Conflict(new ProblemDetails
            {
                Title  = "Вече докладвано.",
                Detail = "Вече сте докладвали това съобщение.",
                Status = 409,
            });

        var report = new MessageReport(callerId, messageId, body.Reason);
        await reportRepo.SaveAsync(report, ct);
        return Results.NoContent();
    }

    // ── GET /admin/reports ────────────────────────────────────────────────────

    private static async Task<IResult> GetAdminReports(
        IReportRepository reportRepo,
        CancellationToken ct = default)
    {
        var reports = await reportRepo.GetPendingAsync(ct);
        return Results.Ok(new AdminReportsResponse
        {
            Reports = reports.Select(ToReportDto).ToList(),
        });
    }

    // ── POST /admin/reports/{reportId}/review ─────────────────────────────────

    private static async Task<IResult> ReviewReport(
        Guid reportId,
        IReportRepository reportRepo,
        CancellationToken ct = default)
    {
        var found = await reportRepo.MarkReviewedAsync(reportId, ct);
        return found ? Results.NoContent() : Results.NotFound();
    }

    // ── GET /admin/global-messages ────────────────────────────────────────────

    private static async Task<IResult> GetAdminGlobalMessages(
        IGlobalMessageBuffer buffer,
        [FromQuery] int limit = 200,
        CancellationToken ct  = default)
    {
        limit = Math.Clamp(limit, 1, 200);
        var messages = await buffer.GetRecentAsync(limit);
        return Results.Ok(new GlobalMessagesResponse { Messages = messages });
    }

    // ── GET /friends ──────────────────────────────────────────────────────────

    private static async Task<IResult> GetFriends(
        ClaimsPrincipal user,
        IFriendshipRepository friendshipRepo,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        var friends = await friendshipRepo.GetFriendsAsync(userId, ct);
        return Results.Ok(new FriendsResponse { Friends = friends });
    }

    // ── GET /friends/requests ─────────────────────────────────────────────────

    private static async Task<IResult> GetFriendRequests(
        ClaimsPrincipal user,
        IFriendshipRepository friendshipRepo,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        var requests = await friendshipRepo.GetPendingRequestsAsync(userId, ct);
        return Results.Ok(new FriendRequestsResponse { Requests = requests });
    }

    // ── GET /friends/count ────────────────────────────────────────────────────

    private static async Task<IResult> GetFriendCount(
        ClaimsPrincipal user,
        IFriendshipRepository friendshipRepo,
        CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return Results.Unauthorized();

        var requests = await friendshipRepo.GetPendingRequestsAsync(userId, ct);
        return Results.Ok(new FriendCountResponse { PendingCount = requests.Count });
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static string? GetUserId(ClaimsPrincipal user)
        => user.GetSubjectId();

    private static DirectMessageDto ToDmDto(DirectMessage m) => new()
    {
        MessageId    = m.Id,
        FromUserId   = m.FromUserId,
        FromUserName = m.FromUserName,
        ToUserId     = m.ToUserId,
        Content      = m.Content,
        SentAt       = m.SentAt,
        IsRead       = m.IsRead,
    };

    private static ReportDto ToReportDto(MessageReport r) => new()
    {
        ReportId   = r.Id,
        ReporterId = r.ReporterId,
        MessageId  = r.MessageId,
        Reason     = r.Reason,
        CreatedAt  = r.CreatedAt,
        IsReviewed = r.IsReviewed,
    };
}

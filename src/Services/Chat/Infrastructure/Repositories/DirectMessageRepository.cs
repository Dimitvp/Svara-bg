using Microsoft.EntityFrameworkCore;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;

namespace Svara.Chat.Infrastructure.Repositories;

public sealed class DirectMessageRepository : IDirectMessageRepository
{
    private readonly ChatDbContext _db;

    public DirectMessageRepository(ChatDbContext db) => _db = db;

    public async Task SaveAsync(DirectMessage message, CancellationToken ct = default)
    {
        await _db.DirectMessages.AddAsync(message, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<DirectMessage>> GetConversationAsync(
        string userA, string userB,
        DateTimeOffset? beforeSentAt, Guid? beforeId,
        int limit, CancellationToken ct = default)
    {
        var query = _db.DirectMessages
            .AsNoTracking()
            .Where(m => !m.IsDeleted &&
                ((m.FromUserId == userA && m.ToUserId == userB) ||
                 (m.FromUserId == userB && m.ToUserId == userA)));

        if (beforeSentAt.HasValue && beforeId.HasValue)
        {
            var pivot = beforeSentAt.Value;
            var pivotId = beforeId.Value;
            query = query.Where(m =>
                m.SentAt < pivot ||
                (m.SentAt == pivot && m.Id.CompareTo(pivotId) < 0));
        }

        return await query
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ConversationSummary>> GetConversationsAsync(
        string userId, CancellationToken ct = default)
    {
        // Read-only: no change tracking, and only the columns the summary needs.
        var messages = await _db.DirectMessages
            .AsNoTracking()
            .Where(m => (m.FromUserId == userId || m.ToUserId == userId) && !m.IsDeleted)
            .OrderByDescending(m => m.SentAt)
            .Select(m => new ConversationMessage(m.FromUserId, m.ToUserId, m.FromUserName, m.Content, m.SentAt, m.IsRead))
            .ToListAsync(ct);

        return messages
            .GroupBy(m => m.FromUserId == userId ? m.ToUserId : m.FromUserId)
            .Select(g =>
            {
                var latest      = g.First();
                var otherUserId = g.Key;
                var otherName   = g
                    .Where(m => m.FromUserId == otherUserId)
                    .Select(m => m.FromUserName)
                    .FirstOrDefault() ?? "";

                var content = latest.Content;
                return new ConversationSummary
                {
                    OtherUserId   = otherUserId,
                    OtherUserName = otherName,
                    LastMessage   = content.Length > 80 ? content[..80] : content,
                    LastMessageAt = latest.SentAt,
                    UnreadCount   = g.Count(m => m.ToUserId == userId && !m.IsRead),
                };
            })
            .OrderByDescending(s => s.LastMessageAt)
            .ToList();
    }

    public async Task MarkReadAsync(string fromUserId, string toUserId, CancellationToken ct = default)
    {
        var unread = await _db.DirectMessages
            .Where(m => m.FromUserId == fromUserId && m.ToUserId == toUserId && !m.IsRead)
            .ToListAsync(ct);

        foreach (var m in unread)
            m.MarkAsRead();

        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default)
        => await _db.DirectMessages
            .CountAsync(m => m.ToUserId == userId && !m.IsRead && !m.IsDeleted, ct);

    public async Task<int> GetConversationUnreadCountAsync(
        string userId, string fromUserId, CancellationToken ct = default)
        => await _db.DirectMessages
            .CountAsync(m => m.ToUserId == userId && m.FromUserId == fromUserId
                          && !m.IsRead && !m.IsDeleted, ct);

    private sealed record ConversationMessage(
        string FromUserId, string ToUserId, string FromUserName, string Content, DateTimeOffset SentAt, bool IsRead);
}

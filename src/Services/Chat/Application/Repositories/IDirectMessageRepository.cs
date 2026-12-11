using Svara.Chat.Application.Dtos;
using Svara.Chat.Domain;

namespace Svara.Chat.Application.Repositories;

public interface IDirectMessageRepository
{
    Task SaveAsync(DirectMessage message, CancellationToken ct = default);

    Task<IReadOnlyList<DirectMessage>> GetConversationAsync(
        string userA, string userB,
        DateTimeOffset? beforeSentAt, Guid? beforeId,
        int limit, CancellationToken ct = default);

    Task<IReadOnlyList<ConversationSummary>> GetConversationsAsync(
        string userId, CancellationToken ct = default);

    Task MarkReadAsync(string fromUserId, string toUserId, CancellationToken ct = default);

    Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default);

    Task<int> GetConversationUnreadCountAsync(string userId, string fromUserId, CancellationToken ct = default);
}

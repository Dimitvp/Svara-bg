using Svara.Chat.Application.Dtos;
using Svara.Chat.Domain;

namespace Svara.Chat.Application.Repositories;

public interface IFriendshipRepository
{
    Task<Friendship?> FindAsync(string userA, string userB, CancellationToken ct = default);
    Task<Friendship?> FindByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Friendship friendship, CancellationToken ct = default);
    Task RemoveAsync(Friendship friendship, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<FriendDto>> GetFriendsAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<FriendRequestDto>> GetPendingRequestsAsync(string userId, CancellationToken ct = default);
    Task<FriendshipStatus?> GetStatusAsync(string userA, string userB, CancellationToken ct = default);
}

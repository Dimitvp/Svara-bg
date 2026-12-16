using Microsoft.EntityFrameworkCore;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Application.Services;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;

namespace Svara.Chat.Infrastructure.Repositories;

public sealed class FriendshipRepository : IFriendshipRepository
{
    private readonly ChatDbContext         _db;
    private readonly IChatConnectionTracker _tracker;

    public FriendshipRepository(ChatDbContext db, IChatConnectionTracker tracker)
    {
        _db      = db;
        _tracker = tracker;
    }

    public Task<Friendship?> FindAsync(string userA, string userB, CancellationToken ct = default)
        => _db.Friendships
            .FirstOrDefaultAsync(f =>
                (f.RequesterId == userA && f.AddresseeId == userB) ||
                (f.RequesterId == userB && f.AddresseeId == userA), ct);

    public Task<Friendship?> FindByIdAsync(Guid id, CancellationToken ct = default)
        => _db.Friendships.FirstOrDefaultAsync(f => f.Id == id, ct);

    public async Task AddAsync(Friendship friendship, CancellationToken ct = default)
        => await _db.Friendships.AddAsync(friendship, ct);

    public Task RemoveAsync(Friendship friendship, CancellationToken ct = default)
    {
        _db.Friendships.Remove(friendship);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);

    public async Task<IReadOnlyList<FriendDto>> GetFriendsAsync(string userId, CancellationToken ct = default)
    {
        var friendships = await _db.Friendships
            .AsNoTracking()
            .Where(f =>
                f.Status == FriendshipStatus.Accepted &&
                (f.RequesterId == userId || f.AddresseeId == userId))
            .ToListAsync(ct);

        return friendships
            .Select(f => new FriendDto(
                FriendId:   f.FriendIdFor(userId),
                FriendName: f.FriendNameFor(userId),
                IsOnline:   _tracker.IsOnline(f.FriendIdFor(userId))))
            .ToList();
    }

    public async Task<IReadOnlyList<FriendRequestDto>> GetPendingRequestsAsync(string userId, CancellationToken ct = default)
    {
        return await _db.Friendships
            .Where(f => f.AddresseeId == userId && f.Status == FriendshipStatus.Pending)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new FriendRequestDto(f.Id, f.RequesterId, f.RequesterName, f.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<FriendshipStatus?> GetStatusAsync(string userA, string userB, CancellationToken ct = default)
    {
        var f = await FindAsync(userA, userB, ct);
        return f?.Status;
    }
}

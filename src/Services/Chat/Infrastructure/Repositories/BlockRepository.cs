using Microsoft.EntityFrameworkCore;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;

namespace Svara.Chat.Infrastructure.Repositories;

public sealed class BlockRepository : IBlockRepository
{
    private readonly ChatDbContext _db;

    public BlockRepository(ChatDbContext db) => _db = db;

    public async Task BlockAsync(string blockerId, string blockedId, CancellationToken ct = default)
    {
        // Check-first to stay compatible with EF InMemory (which doesn't throw DbUpdateException for PK dupes).
        var exists = await _db.BlockedUsers
            .AnyAsync(b => b.BlockerId == blockerId && b.BlockedId == blockedId, ct);

        if (exists) return;

        _db.BlockedUsers.Add(new BlockedUser(blockerId, blockedId));
        await _db.SaveChangesAsync(ct);
    }

    public async Task<bool> UnblockAsync(string blockerId, string blockedId, CancellationToken ct = default)
    {
        var entity = await _db.BlockedUsers.FindAsync([blockerId, blockedId], ct);
        if (entity is null) return false;

        _db.BlockedUsers.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public Task<bool> IsBlockedAsync(string userA, string userB, CancellationToken ct = default)
        => _db.BlockedUsers.AnyAsync(
            b => (b.BlockerId == userA && b.BlockedId == userB) ||
                 (b.BlockerId == userB && b.BlockedId == userA),
            ct);

    public async Task<IReadOnlyList<BlockedUserDto>> GetBlockedByAsync(string blockerId, CancellationToken ct = default)
        => await _db.BlockedUsers
            .Where(b => b.BlockerId == blockerId)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BlockedUserDto { BlockedUserId = b.BlockedId, CreatedAt = b.CreatedAt })
            .ToListAsync(ct);
}

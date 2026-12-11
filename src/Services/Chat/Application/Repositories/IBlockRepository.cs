using Svara.Chat.Application.Dtos;

namespace Svara.Chat.Application.Repositories;

public interface IBlockRepository
{
    Task BlockAsync(string blockerId, string blockedId, CancellationToken ct = default);

    /// <summary>Returns true if the record was found and removed; false if the block did not exist.</summary>
    Task<bool> UnblockAsync(string blockerId, string blockedId, CancellationToken ct = default);

    /// <summary>Bidirectional — true if either (A→B) or (B→A) block exists.</summary>
    Task<bool> IsBlockedAsync(string userA, string userB, CancellationToken ct = default);

    Task<IReadOnlyList<BlockedUserDto>> GetBlockedByAsync(string blockerId, CancellationToken ct = default);
}

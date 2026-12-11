using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface ISessionService
{
    /// Returns false if the player is already seated at a different table.
    Task<bool> TryJoinTableAsync(PlayerId playerId, TableId tableId);

    Task LeaveTableAsync(PlayerId playerId);

    /// <summary>
    /// Releases every player's table lock. Only for Game startup: tables live in memory, so after
    /// a restart every lock points at a table that no longer exists (a hard kill never ran the
    /// per-player <see cref="LeaveTableAsync"/>), and would refuse the player any new table.
    /// </summary>
    Task ReleaseAllAsync();
}

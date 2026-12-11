using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Takes a player's seat away without them asking to leave: the round they were in is settled
/// (completed if only one player is left in it, or its pot returned), their chips are paid back
/// to their Identity balance, and the table and lobby see the seat go.
/// </summary>
public interface ISeatRemovalService
{
    /// <summary>The player's socket dropped and the disconnect grace period ran out.</summary>
    Task RemoveDisconnectedAsync(Table table, PlayerId playerId);

    /// <summary>
    /// The player is still connected but nobody is at the screen (<see cref="Domain.Entities.Seat.IsAbandoned"/>):
    /// their client is told why and sent back to the lobby before the seat is removed.
    /// </summary>
    Task RemoveAbandonedAsync(Table table, PlayerId playerId);
}

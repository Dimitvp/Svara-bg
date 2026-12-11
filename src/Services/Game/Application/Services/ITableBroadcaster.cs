using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;

namespace Svara.Game.Application.Services;

/// <summary>Pushes a table's state and the players' private hands to its SignalR clients.</summary>
public interface ITableBroadcaster
{
    /// <summary>
    /// Sends "TableUpdated" to everyone at the table (players and kibitzers), then re-syncs the
    /// turn-action backstop to whoever's turn it now is — every state change can change that.
    /// </summary>
    Task BroadcastStateAsync(Table table, IReadOnlyList<string>? svarkaWinnerIds = null, CancellationToken ct = default);

    /// <summary>Sends each seat's own cards ("HandDealt") to that player only.</summary>
    Task SendHandsAsync(IEnumerable<Seat> seats, CancellationToken ct = default);
}

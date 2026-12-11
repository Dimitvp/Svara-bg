using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>What a seated player is owed if their table vanished now (see Table.StackAtHandStart).</summary>
public sealed record SeatEscrow(PlayerId PlayerId, TableId TableId, decimal Amount);

/// <summary>
/// Durable copy of every seat's stack, kept outside the Game process: tables live only in memory,
/// so after a crash this is the only record of the chips players had at their tables. One entry
/// per seat (player + table) — a new seat never overwrites what an older, still unrefunded one is
/// owed. Writes never throw: a failure is logged and play goes on.
/// </summary>
public interface ISeatEscrowStore
{
    Task RecordAsync(PlayerId playerId, TableId tableId, decimal amount);

    Task RemoveAsync(PlayerId playerId, TableId tableId);

    /// <summary>Every entry, including those of tables that no longer exist. Throws if the store is unreachable.</summary>
    Task<IReadOnlyList<SeatEscrow>> GetAllAsync();
}

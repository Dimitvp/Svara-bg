using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// The one place table chips go back to Identity, and the only code that keeps the seat escrow
/// (<see cref="ISeatEscrowStore"/>) in step with the tables — so no player loses the chips at their
/// table when a player leaves, the Game service stops, or it crashes.
/// Every payout credits Identity first and only then drops the escrow entry: a failure between
/// the two can at worst pay twice (after a restart), never lose.
/// </summary>
public interface ITableSettlementService
{
    /// <summary>
    /// Writes every seat's stack at hand start to the escrow. Call after a buy-in, at each hand
    /// start, and whenever a pot is paid out (the only moments that value changes).
    /// </summary>
    Task RecordStacksAsync(Table table);

    /// <summary>
    /// Pays a player leaving <paramref name="tableId"/> the chips they take with them. Returns
    /// whether Identity confirmed the credit; on failure the escrow entry stays for the next
    /// startup to pay, and the failure is logged.
    /// </summary>
    Task<bool> PayOutAsync(PlayerId playerId, TableId tableId, decimal amount, CancellationToken ct = default);

    /// <summary>
    /// Pays the only player left in a hand the pot of that abandoned hand (see
    /// Table.AbandonCurrentRound), then brings the escrow up to date.
    /// </summary>
    Task PayOutAbandonedPotAsync(Table table, PlayerId playerId, decimal pot);

    /// <summary>
    /// Tells every seated player's client the server is restarting (their chips are being paid
    /// back). Synchronous and fire-and-forget on purpose: it runs from an ApplicationStopping
    /// callback, the last moment the clients are still connected — SignalR closes every connection
    /// from its own ApplicationStopping callback, before any async shutdown hook runs.
    /// </summary>
    void AnnounceShutdown();

    /// <summary>
    /// Graceful shutdown: voids the hand in progress at every table, pays every seated player their
    /// stack at hand start and releases their table locks. Credits run in parallel;
    /// <paramref name="ct"/> bounds them.
    /// </summary>
    Task SettleAllTablesAsync(CancellationToken ct);

    /// <summary>
    /// Pays out every escrow entry whose table no longer exists — what a crashed process left —
    /// and returns how many could not be paid yet (they stay for the next attempt). Throws if the
    /// escrow cannot be read.
    /// </summary>
    Task<int> PayOutOrphanedEscrowAsync(CancellationToken ct);
}

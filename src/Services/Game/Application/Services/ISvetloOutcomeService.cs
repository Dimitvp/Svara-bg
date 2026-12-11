using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Resolves and broadcasts the outcome of a Светло (Svetlo) declaration. Shared by the Hub's
/// manual declaration path and the server-side turn-action timeout backstop
/// (<see cref="ITurnTimeoutService"/>), so both routes go through the exact same state machine
/// instead of maintaining two copies of it.
/// </summary>
public interface ISvetloOutcomeService
{
    /// <summary>
    /// Checks for a 0-chip Active seat in NormalBet and, if found, auto-declares it as Светло
    /// and resolves the outcome. Returns true if auto-Svetlo was triggered — the caller must
    /// not broadcast state separately, this already did.
    /// </summary>
    Task<bool> TryHandleAutoSvetloAsync(Table table, Round round, TableId tableId, CancellationToken ct = default);

    /// <summary>
    /// Dispatches the result of <see cref="Round.ResolveSvetloOutcome"/> to the correct
    /// SignalR events, pot awards, and table-state broadcasts.
    /// </summary>
    Task HandleSvetloOutcomeAsync(
        Table table, Round round, TableId tableId,
        PlayerId svetloPlayerId, SvetloOutcome outcome, CancellationToken ct = default);
}

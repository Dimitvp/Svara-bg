using Microsoft.Extensions.Logging;
using Svara.Game.Application.Services;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Hubs;

public sealed class TurnTimeoutHandler(
    ITableManager tables,
    ISvetloOutcomeService svetlo,
    IRoundCompletionService roundCompletion,
    ITurnTimeoutService turnTimeout,
    ITableBroadcaster broadcaster,
    ILogger<TurnTimeoutHandler> logger) : ITurnTimeoutHandler
{
    public async Task HandleTimeoutAsync(TableId tableId, PlayerId actorId, RoundPhase phase)
    {
        var table = tables.FindTable(tableId);
        if (table is null) return;

        var round = table.CurrentRound;
        // Stale timer — the actor already acted, or something else moved the round on.
        if (round is null || round.Phase != phase || round.CurrentActorId != actorId) return;

        var seat = table.FindSeat(actorId);
        if (seat is null)
        {
            // The round is waiting for a player who is no longer at the table: nobody can ever
            // take this turn, so the table would hang forever (prod, 2026-10-24). Leaving takes
            // the player out of the turn order, so this should not happen — free the table anyway.
            logger.LogError(
                "Table stuck: player {PlayerId} is to act at table {TableId} (phase {Phase}) but is no longer seated. Withdrawing them from the hand.",
                actorId, tableId, phase);
            round.WithdrawPlayer(actorId);
            await AdvanceAsync(table, round, tableId);
            return;
        }

        logger.LogInformation(
            "Applying default action for player {PlayerId} at table {TableId} after turn-action timeout (phase {Phase}).",
            actorId, tableId, phase);

        try
        {
            if (phase == RoundPhase.BlindBet)
            {
                // Check for a mid-blind 0-chip event (A6 refund) BEFORE ending blind betting —
                // once EndBlindBetting runs, Phase is already NormalBet and the blind-refund path
                // in TryHandleAutoSvetloAsync would never trigger.
                if (await svetlo.TryHandleAutoSvetloAsync(table, round, tableId))
                {
                    turnTimeout.Sync(table);
                    return;
                }
                round.EndBlindBetting(actorId);
            }
            else // NormalBet
            {
                round.PlaceBet(seat, BetAction.Fold, 0);
            }
        }
        catch (InvalidOperationException ex)
        {
            // The default action was refused, so the turn has not moved: unless the player acts,
            // the table is stuck. Never swallow this silently.
            logger.LogError(ex,
                "Table stuck: the default action for player {PlayerId} at table {TableId} (phase {Phase}) was refused.",
                actorId, tableId, phase);
            return;
        }

        await AdvanceAsync(table, round, tableId);
    }

    /// <summary>Settles the hand if betting is over, otherwise shows the next turn and arms its timer.</summary>
    private async Task AdvanceAsync(Table table, Round round, TableId tableId)
    {
        if (round.IsReadyToComplete)
            await roundCompletion.CompleteRoundAsync(table, round, tableId);
        else if (!await svetlo.TryHandleAutoSvetloAsync(table, round, tableId))
            await broadcaster.BroadcastStateAsync(table);

        // Arm the backstop for whoever's turn it is now (or disarm if betting is over).
        turnTimeout.Sync(table);
    }
}

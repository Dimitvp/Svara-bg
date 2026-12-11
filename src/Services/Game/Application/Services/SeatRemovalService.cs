using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class SeatRemovalService(
    ITableManager tables,
    ISessionService sessions,
    IHubContext<Hubs.GameHub> hubContext,
    IRoundCompletionService roundCompletion,
    ITableBroadcaster broadcaster,
    ITableSettlementService settlement,
    ISeatSessionRecorder seatSessions,
    ILogger<SeatRemovalService> logger) : ISeatRemovalService
{
    public async Task RemoveDisconnectedAsync(Table table, PlayerId playerId)
    {
        if (!await RemoveSeatAsync(table, playerId, SeatEndReason.Disconnected)) return;

        await hubContext.Clients.Group(GroupName(table.Id))
            .SendAsync("PlayerDisconnected", new { tableId = GroupName(table.Id), playerId = playerId.Value.ToString() });
        await hubContext.Clients.Group("lobby").SendAsync("PublicTablesUpdated");

        logger.LogInformation("Player {PlayerId} timed out and removed from table {TableId}.",
            playerId, table.Id);
    }

    public async Task RemoveAbandonedAsync(Table table, PlayerId playerId)
    {
        if (table.FindSeat(playerId) is null) return;

        // Unlike a dropped socket, this player still holds the one-table lock and the table's
        // group: release both, and tell their client before the table state drops the seat.
        await sessions.LeaveTableAsync(playerId);
        if (tables.GetConnectionForPlayer(playerId) is { } connectionId)
        {
            await hubContext.Clients.Client(connectionId).SendAsync("RemovedAsAbandoned", GroupName(table.Id));
            await hubContext.Groups.RemoveFromGroupAsync(connectionId, GroupName(table.Id));
        }

        if (!await RemoveSeatAsync(table, playerId, SeatEndReason.Abandoned)) return;

        await hubContext.Clients.Group("lobby").SendAsync("PublicTablesUpdated");

        logger.LogInformation(
            "Player {PlayerId} removed from table {TableId}: {Votes} start-round votes in a row went unanswered.",
            playerId, table.Id, Domain.Entities.Seat.MaxUnansweredStartVotes);
    }

    /// <summary>Removes the seat and settles what it leaves behind. False if it was already gone.</summary>
    private async Task<bool> RemoveSeatAsync(Table table, PlayerId playerId, SeatEndReason reason)
    {
        var seat = table.FindSeat(playerId);
        if (seat is null) return false;

        var finalChips     = seat.Chips;
        var preLeaveRound  = table.CurrentRound;
        var potBeforeLeave = preLeaveRound is { Phase: not RoundPhase.Complete }
                             ? preLeaveRound.Pot.Total
                             : 0m;

        table.Leave(playerId);
        seatSessions.SeatEnded(table, seat, reason);

        var round = table.CurrentRound;
        if (round is { IsReadyToComplete: true })
        {
            await roundCompletion.CompleteRoundAsync(table, round, table.Id);
        }
        else
        {
            var remaining = table.Seats.ToList();

            if (potBeforeLeave > 0)
            {
                if (remaining.Count == 0)
                {
                    finalChips += potBeforeLeave;
                }
                else if (remaining.Count == 1 && round is { Phase: not RoundPhase.Complete })
                {
                    var abandoned = table.AbandonCurrentRound();
                    await settlement.PayOutAbandonedPotAsync(table, remaining[0].PlayerId, abandoned);
                }
            }

            if (table.Seats.Count == 0)
                tables.MarkEmpty(table.Id, DateTime.UtcNow);
            else
            {
                // Also re-syncs the turn backstop: table.Leave() may have force-folded the
                // removed player mid-turn, changing who the current actor is.
                await broadcaster.BroadcastStateAsync(table);
            }
        }

        await settlement.PayOutAsync(playerId, table.Id, finalChips, CancellationToken.None);
        return true;
    }

    private static string GroupName(TableId tableId) => tableId.Value.ToString();
}

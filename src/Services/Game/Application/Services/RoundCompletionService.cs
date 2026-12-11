using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class RoundCompletionService(
    ITableManager tables,
    IRoundEventPublisher publisher,
    IHandScorer handScorer,
    IHubContext<Hubs.GameHub> hubContext,
    ITableBroadcaster broadcaster,
    ITableSettlementService settlement,
    ISvarkaTimeoutService svarkaTimeout,
    ILogger<RoundCompletionService> logger) : IRoundCompletionService
{
    public async Task CompleteRoundAsync(Table table, Round round, TableId tableId, CancellationToken cancellationToken = default)
    {
        var activeSeats = table.Seats.Where(s => s.IsActive).ToList();
        var result      = round.Showdown(activeSeats, table.Rules);

        // Uncontested win: only one seat was still in the hand, so nobody called/paid to see it.
        // Never auto-reveal here — the winner gets a timed choice below instead, no matter the
        // table's normal reveal policy.
        var isUncontested = activeSeats.Count == 1;

        if (!result.IsSvarka)
        {
            var winners = table.Seats.Where(s => result.Winners.Contains(s.PlayerId)).ToList();
            var potSize = round.Pot.Total;
            round.AwardPot(winners);
            await settlement.RecordStacksAsync(table);
            table.RecordPotWon(round.Pot.Total);
            await hubContext.Clients.Group("lobby").SendAsync("PublicTablesUpdated", cancellationToken);

            tables.AddRoundHistory(
                tableId,
                winners[0].DisplayName,
                result.WinningHand.Type.ToString(),
                potSize,
                (double)result.WinningHand.Score);

            if (!isUncontested && (table.IsHouseTable || table.Rules.CardRevealPolicy == CardRevealPolicy.AutoReveal))
                ApplyAutoReveal(table);

            var svarkaChain = tables.GetAndResetSvarkaCount(tableId);
            if (RoundCompletedEventFactory.Create(table, round, result, svarkaChain, handScorer) is { } completed)
                await publisher.PublishRoundCompletedAsync(completed, cancellationToken);

            await hubContext.Clients.Group(tableId.Value.ToString()).SendAsync("RoundResult", new
            {
                tableId           = tableId.Value.ToString(),
                winnerNames       = winners.Select(w => w.DisplayName).ToList(),
                winnerIds         = winners.Select(w => w.PlayerId.Value.ToString()).ToList(),
                pot               = potSize,
                winnerCombination = result.WinningHand.Type.ToString(),
                winnerScore       = (double)result.WinningHand.Score,
                isSvarka          = result.IsSvarka,
            }, cancellationToken);

            await broadcaster.BroadcastStateAsync(table, ct: cancellationToken);

            if (isUncontested || (!table.IsHouseTable && table.Rules.CardRevealPolicy == CardRevealPolicy.TimedChoiceReveal))
                await StartTimedRevealAsync(table, tableId);
        }
        else
        {
            var svarkaWinners = table.Seats.Where(s => result.Winners.Contains(s.PlayerId)).ToList();
            var winnerIds     = result.Winners.Select(id => id.Value.ToString()).ToList();
            tables.StoreSvarkaWinners(tableId, winnerIds);
            svarkaTimeout.Arm(table);

            if (table.IsHouseTable || table.Rules.CardRevealPolicy == CardRevealPolicy.AutoReveal)
                ApplyAutoReveal(table);

            await broadcaster.BroadcastStateAsync(table, winnerIds, cancellationToken);

            await hubContext.Clients.Group(tableId.Value.ToString()).SendAsync("RoundResult", new
            {
                tableId     = tableId.Value.ToString(),
                winnerNames = svarkaWinners.Select(w => w.DisplayName).ToList(),
                winnerIds,
                pot         = round.Pot.Total,
                isSvarka    = result.IsSvarka,
            }, cancellationToken);

            if (!table.IsHouseTable && table.Rules.CardRevealPolicy == CardRevealPolicy.TimedChoiceReveal)
                await StartTimedRevealAsync(table, tableId);

            // Invite non-tied seated players to decide whether to join the svarka.
            var entryFee = round.Pot.SvarkaCost(svarkaWinners.Count);
            var tiedIds  = result.Winners.ToHashSet();
            var nonTiedSeats = table.Seats
                .Where(s => !tiedIds.Contains(s.PlayerId)
                         && s.Status is not SeatStatus.Out)
                .ToList();
            foreach (var seat in nonTiedSeats)
            {
                var connId = tables.GetConnectionForPlayer(seat.PlayerId);
                if (connId is not null)
                    await hubContext.Clients.Client(connId).SendAsync("SvarkaJoinWindow", new
                    {
                        tableId        = tableId.Value.ToString(),
                        entryFee,
                        timeoutSeconds = GameLimits.SvarkaJoinTimeoutSeconds,
                    }, cancellationToken);
            }
        }
    }

    private static void ApplyAutoReveal(Table table)
    {
        foreach (var seat in table.Seats.Where(s => s.IsActive && s.Hand is not null))
            seat.RevealCards();
    }

    private async Task StartTimedRevealAsync(Table table, TableId tableId)
    {
        var seats = table.Seats.Where(s => s.IsActive && s.Hand is not null).ToList();
        var ct    = tables.GetOrCreateRevealToken(tableId);

        foreach (var seat in seats)
        {
            var connectionId = tables.GetConnectionForPlayer(seat.PlayerId);
            if (connectionId is not null)
                await hubContext.Clients.Client(connectionId).SendAsync("RevealChoiceRequired", new
                {
                    timeoutSeconds = GameLimits.RevealChoiceTimeoutSeconds,
                    tableId        = tableId.Value.ToString(),
                }, ct);
        }

        _ = Task.Run(() => RequestRevealChoicesAsync(table, tableId, seats, ct), ct);
    }

    private async Task RequestRevealChoicesAsync(Table table, TableId tableId, List<Seat> seats, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(GameLimits.RevealChoiceTimeoutSeconds), ct);

            if (ct.IsCancellationRequested) return;

            // No response within the window is not consent — cards stay hidden, same as an
            // explicit decline.
            foreach (var seat in seats.Where(s => !s.CardsRevealed && !s.RevealDeclined))
                seat.DeclineReveal();

            await broadcaster.BroadcastStateAsync(table, ct: ct);
        }
        catch (OperationCanceledException)
        {
            // Reveal window was cancelled (all players decided early, or the round ended).
        }
        catch (Exception ex)
        {
            // BUG-6: this runs on a detached Task — swallow nothing silently.
            logger.LogError(ex, "Timed reveal for table {TableId} failed.", tableId.Value);
        }
    }
}

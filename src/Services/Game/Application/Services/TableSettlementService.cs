using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class TableSettlementService(
    ITableManager tables,
    IIdentityChipsService chips,
    ISeatEscrowStore escrow,
    ISessionService sessions,
    IHubContext<Hubs.GameHub> hubContext,
    ILogger<TableSettlementService> logger) : ITableSettlementService
{
    public async Task RecordStacksAsync(Table table)
    {
        foreach (var stack in table.StacksAtHandStart())
            await escrow.RecordAsync(stack.PlayerId, table.Id, stack.Amount);
    }

    public async Task<bool> PayOutAsync(PlayerId playerId, TableId tableId, decimal amount, CancellationToken ct = default)
    {
        // What is owed now, not the stack at hand start: a player leaving mid-hand forfeits what
        // they already put into the pot, and a crash before the credit must not pay that back.
        await escrow.RecordAsync(playerId, tableId, amount);
        return await CreditThenReleaseAsync(playerId, tableId, amount, ct);
    }

    public async Task PayOutAbandonedPotAsync(Table table, PlayerId playerId, decimal pot)
    {
        if (pot <= 0) return;
        if (await chips.AddChipsAsync(playerId, pot, CancellationToken.None) != ChipCreditResult.Credited)
            logger.LogError("Abandoned pot {Amount} could not be paid to {PlayerId} (table {TableId})",
                pot, playerId.Value, table.Id.Value);
        await RecordStacksAsync(table);
    }

    public async Task SettleAllTablesAsync(CancellationToken ct)
    {
        var owed = new List<(TableId TableId, PlayerId PlayerId, decimal Amount)>();
        foreach (var table in tables.GetAllTables())
        {
            foreach (var stack in table.VoidHandAndEmpty())
                owed.Add((table.Id, stack.PlayerId, stack.Amount));
            tables.DeleteTable(table.Id);
        }

        logger.LogInformation("Shutdown: paying out {Seats} seated player(s)", owed.Count);
        var paid = await Task.WhenAll(owed.Select(async seat =>
        {
            var ok = await CreditThenReleaseAsync(seat.PlayerId, seat.TableId, seat.Amount, ct);
            await sessions.LeaveTableAsync(seat.PlayerId);
            return ok;
        }));

        var failed = paid.Count(ok => !ok);
        if (failed > 0)
            logger.LogError("Shutdown: {Failed} of {Seats} payout(s) failed — left in the seat escrow for the next start",
                failed, owed.Count);
    }

    public async Task<int> PayOutOrphanedEscrowAsync(CancellationToken ct)
    {
        var entries    = await escrow.GetAllAsync();
        var liveTables = tables.GetAllTables().Select(t => t.Id).ToHashSet();
        var orphaned   = entries.Where(e => !liveTables.Contains(e.TableId)).ToList();
        if (orphaned.Count > 0)
            logger.LogWarning("Paying out {Count} seat(s) left by a Game process that did not shut down cleanly", orphaned.Count);

        var remaining = 0;
        foreach (var entry in orphaned)
            if (!await CreditThenReleaseAsync(entry.PlayerId, entry.TableId, entry.Amount, ct))
                remaining++;
        return remaining;
    }

    private async Task<bool> CreditThenReleaseAsync(PlayerId playerId, TableId tableId, decimal amount, CancellationToken ct)
    {
        if (amount > 0)
        {
            ChipCreditResult credit;
            try
            {
                credit = await chips.AddChipsAsync(playerId, amount, ct);
            }
            catch (OperationCanceledException)
            {
                credit = ChipCreditResult.Failed;
            }

            if (credit == ChipCreditResult.Failed)
            {
                logger.LogError("Payout of {Amount} to {PlayerId} (table {TableId}) failed — kept in the seat escrow",
                    amount, playerId.Value, tableId.Value);
                return false;
            }

            // The account is gone (e.g. a guest cleaned up): nobody left to pay, and retrying
            // forever cannot change that. Logged once — the entry is dropped right below.
            if (credit == ChipCreditResult.PlayerNotFound)
                logger.LogError("Payout of {Amount} to {PlayerId} (table {TableId}) dropped: the player no longer exists in Identity",
                    amount, playerId.Value, tableId.Value);
        }

        await escrow.RemoveAsync(playerId, tableId);
        return true;
    }

    public void AnnounceShutdown()
    {
        foreach (var seat in tables.GetAllTables().SelectMany(t => t.Seats))
            _ = NotifyServerRestartingAsync(seat.PlayerId);
    }

    private async Task NotifyServerRestartingAsync(PlayerId playerId)
    {
        var connectionId = tables.GetConnectionForPlayer(playerId);
        if (connectionId is null) return;
        try
        {
            await hubContext.Clients.Client(connectionId).SendAsync("ServerRestarting");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not tell {PlayerId} the server is restarting", playerId.Value);
        }
    }
}

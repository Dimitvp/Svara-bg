using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class StartVoteService(
    ITableManager tables,
    IRoundStarter roundStarter,
    ISeatRemovalService seatRemoval,
    IHubContext<Hubs.GameHub> hubContext,
    ILogger<StartVoteService> logger,
    TimeSpan? timeout = null) : IStartVoteService
{
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(GameLimits.StartVoteTimeoutSeconds);

    public void ArmTimeout(TableId tableId, Guid voteId)
        => _ = Task.Run(() => CloseWhenDueAsync(tableId, voteId), CancellationToken.None);

    public async Task FinalizeAsync(Table table, Guid voteId)
    {
        var snapshot = tables.TakeStartVote(table.Id, voteId);
        if (snapshot is null) return; // already closed by a concurrent caller

        // The vote is closed from here on: every path below must tell the table, or the
        // clients keep the popup open at 0s with nothing left on the server to close it.
        try
        {
            await RemoveAbandonedSeatsAsync(table, snapshot);

            var sittingOut = snapshot.Askable
                .Where(p => !snapshot.Votes.TryGetValue(p, out var v) || !v)
                .ToHashSet();

            await roundStarter.StartAsync(table, sittingOut);
        }
        catch (InvalidOperationException ex)
        {
            await SendCancelledAsync(table, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing start-round vote {VoteId} at table {TableId} failed", voteId, table.Id.Value);
            await SendCancelledAsync(table, "Кръгът не започна. Опитай отново.");
        }
    }

    private Task SendCancelledAsync(Table table, string reason)
        => hubContext.Clients.Group(table.Id.Value.ToString()).SendAsync("StartRoundCancelled", new
        {
            tableId   = table.Id.Value.ToString(),
            voterName = (string?)null,
            reason,
        });

    public async Task PlayerLeftAsync(Table table, PlayerId playerId)
    {
        if (tables.DropFromStartVote(table.Id, playerId) is not { } snapshot) return;

        if (snapshot.AllResponded)
        {
            await FinalizeAsync(table, snapshot.VoteId);
            return;
        }

        var tableId = table.Id.Value.ToString();
        await hubContext.Clients.Group(tableId).SendAsync("StartVoteUpdated", StartVoteMessages.Updated(tableId, snapshot));
    }

    /// <summary>
    /// Counts this vote toward each asked seat's unanswered streak, and removes the seats
    /// whose streak is now long enough to mean nobody is there.
    /// </summary>
    private async Task RemoveAbandonedSeatsAsync(Table table, StartVoteSnapshot snapshot)
    {
        var abandoned = new List<PlayerId>();
        foreach (var playerId in snapshot.Askable)
        {
            if (table.FindSeat(playerId) is not { } seat) continue;

            if (snapshot.Votes.ContainsKey(playerId))
            {
                seat.AnswerStartVote();
                continue;
            }

            seat.MissStartVote();
            if (seat.IsAbandoned) abandoned.Add(playerId);
        }

        foreach (var playerId in abandoned)
            await seatRemoval.RemoveAbandonedAsync(table, playerId);
    }

    private async Task CloseWhenDueAsync(TableId tableId, Guid voteId)
    {
        try
        {
            await Task.Delay(_timeout);

            if (tables.FindTable(tableId) is { } table)
                await FinalizeAsync(table, voteId);
        }
        catch (Exception ex)
        {
            // Runs on a detached task: a failure must not vanish silently.
            logger.LogError(ex, "Closing start-round vote {VoteId} at table {TableId} failed", voteId, tableId.Value);
        }
    }
}

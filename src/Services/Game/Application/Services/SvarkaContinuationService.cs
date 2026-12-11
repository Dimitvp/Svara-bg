using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class SvarkaContinuationService(
    ITableManager tables,
    ISvetloOutcomeService svetlo,
    ITableSettlementService settlement,
    ISvarkaTimeoutService svarkaTimeout,
    ITableBroadcaster broadcaster,
    IHubContext<Hubs.GameHub> hubContext) : ISvarkaContinuationService
{
    private readonly ConcurrentDictionary<TableId, SemaphoreSlim> _gates = new();

    public async Task<bool> ContinueAsync(Table table, Round svarkaRound, IReadOnlyList<PlayerId> extraJoiners, CancellationToken ct = default)
    {
        var gate = _gates.GetOrAdd(table.Id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Re-validated under the gate: a tied player's click and the timeout can race, and only
            // the first may continue (the second finds the new round and does nothing).
            if (table.CurrentRound != svarkaRound || svarkaRound.Phase != RoundPhase.Svarka) return false;
            var winnerIds = tables.GetSvarkaWinners(table.Id);
            if (winnerIds is not { Count: > 0 }) return false;

            await ContinueLockedAsync(table, svarkaRound, winnerIds, extraJoiners, ct);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task ContinueLockedAsync(Table table, Round round, IReadOnlyList<string> winnerIds,
        IReadOnlyList<PlayerId> extraJoiners, CancellationToken ct)
    {
        svarkaTimeout.Cancel(table.Id);
        var tiedPlayers = winnerIds.Select(id => new PlayerId(Guid.Parse(id))).ToList();

        // Merge server-registered joiners (from RegisterSvarkaJoin calls) with any explicitly
        // passed ids. Both paths are valid; deduplication is safe.
        var joiningCandidates = tables.GetAndClearSvarkaJoiners(table.Id)
            .Concat(extraJoiners)
            .Where(id => !tiedPlayers.Contains(id))
            .Distinct()
            .ToList();

        var entryFee = round.Pot.SvarkaCost(tiedPlayers.Count);

        var joiningPlayers = new List<PlayerId>();
        foreach (var joiningId in joiningCandidates)
        {
            var joiningSeat = table.Seats.FirstOrDefault(s => s.PlayerId == joiningId);
            if (joiningSeat is null) continue;
            if (joiningSeat.Status is SeatStatus.Out) continue;  // 0 chips
            if (joiningSeat.Chips < entryFee) continue;          // can't afford entry fee
            joiningPlayers.Add(joiningId);
        }

        // Tied players who have left can't play it: fewer than two players left means no Svarka.
        var participants = tiedPlayers.Where(p => table.FindSeat(p) is not null).Concat(joiningPlayers).ToList();
        if (participants.Count < 2)
        {
            await SettleUnplayableSvarkaAsync(table, round, participants, ct);
            return;
        }

        // Check before incrementing: is this Svarka in Svetlo mode?
        var svetloPlayerIds = tables.GetSvetloPlayerIds(table.Id);

        tables.IncrementSvarkaCount(table.Id);
        var newRound = table.ContinueSvarka(tiedPlayers, joiningPlayers);
        await settlement.RecordStacksAsync(table);

        var seats = table.Seats
            .Where(s => tiedPlayers.Contains(s.PlayerId) || joiningPlayers.Contains(s.PlayerId))
            .ToList();

        tables.StoreSvarkaWinners(table.Id, []);

        if (svetloPlayerIds is { Count: > 0 })
        {
            // Svetlo Svarka: mark EVERY previously-tied Light player's hand as face-up (they all
            // remain in Svetlo mode, not just one — C2/C3 fix), then immediately evaluate — no
            // intermediate betting phase in Svetlo Svarka.
            foreach (var lightPlayerId in svetloPlayerIds)
            {
                var lightSeat = table.Seats.FirstOrDefault(s => s.PlayerId == lightPlayerId);
                if (lightSeat?.Status == SeatStatus.Active)
                    lightSeat.RevealForSvetlo();
            }

            var outcome = newRound.ResolveSvetloOutcome(svetloPlayerIds[0], table.Rules);

            // Broadcast first so clients see revealed cards; send private hands in parallel.
            await broadcaster.BroadcastStateAsync(table, ct: ct);
            await broadcaster.SendHandsAsync(seats, ct);
            await svetlo.HandleSvetloOutcomeAsync(table, newRound, table.Id, svetloPlayerIds[0], outcome, ct);
        }
        else
        {
            await broadcaster.BroadcastStateAsync(table, ct: ct);
            await broadcaster.SendHandsAsync(seats, ct);

            // A8: a joining player whose entry fee exactly exhausted their chips plays this
            // Svarka hand in forced Svetlo mode from the start — no blind betting, straight to
            // Light (mirrors the ante-exhausted case in DoStartRoundAsync).
            await svetlo.TryHandleAutoSvetloAsync(table, newRound, table.Id, ct);
        }
    }

    /// <summary>
    /// A Svarka with one player left to play it is won by that player uncontested; with nobody
    /// left it is voided — every contributor gets back what they put in, those who have left the
    /// table through their account. Nobody pays an entry fee either way.
    /// </summary>
    private async Task SettleUnplayableSvarkaAsync(Table table, Round round, IReadOnlyList<PlayerId> participants, CancellationToken ct)
    {
        tables.StoreSvarkaWinners(table.Id, []);
        tables.StoreSvetloPlayerIds(table.Id, null);
        tables.GetAndResetSvarkaCount(table.Id);

        if (participants.Count == 1)
        {
            var winner = table.FindSeat(participants[0])!;
            var pot    = round.Pot.Total;
            table.AwardSvarkaUncontested(winner.PlayerId);
            table.RecordPotWon(pot);
            await settlement.RecordStacksAsync(table);

            await hubContext.Clients.Group(table.Id.Value.ToString()).SendAsync("RoundResult", new
            {
                tableId     = table.Id.Value.ToString(),
                winnerNames = new[] { winner.DisplayName },
                winnerIds   = new[] { winner.PlayerId.Value.ToString() },
                pot,
                isSvarka    = false,
            }, ct);
        }
        else
        {
            foreach (var owed in table.VoidSvarka())
                await settlement.PayOutAsync(owed.PlayerId, table.Id, owed.Amount, CancellationToken.None);
            await settlement.RecordStacksAsync(table);
        }

        await broadcaster.BroadcastStateAsync(table, ct: ct);
    }
}

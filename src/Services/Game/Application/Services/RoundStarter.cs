using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class RoundStarter(
    ITableManager tables,
    ITableSettlementService settlement,
    ITableBroadcaster broadcaster,
    ISvetloOutcomeService svetlo) : IRoundStarter
{
    public async Task StartAsync(Table table, IReadOnlyCollection<PlayerId>? sittingOut = null, CancellationToken ct = default)
    {
        // Kill any lingering reveal-choice background task from the previous round.
        tables.CancelRevealToken(table.Id);

        // BUG-4: require at least 2 players who can afford the ante and are actually playing this round
        var fundedCount = table.Seats.Count(s =>
            s.Status is not SeatStatus.Out && s.Chips >= table.Rules.AnteAmount
            && (sittingOut is null || !sittingOut.Contains(s.PlayerId)));
        if (fundedCount < 2)
            throw new InvalidOperationException("Нужни са поне 2 играча с достатъчно стотинки за антето.");

        var round = table.StartRound(sittingOut);

        var activeSeats = table.Seats
            .Where(s => s.Status is not SeatStatus.Out)
            .Where(s => sittingOut is null || !sittingOut.Contains(s.PlayerId))
            .ToList();
        round.CollectAntes(activeSeats, table.Rules.AnteAmount);
        round.DealCards(activeSeats);
        await settlement.RecordStacksAsync(table);

        // If any player has 0 chips after ante, skip blind betting entirely — go straight to NormalBet
        round.SkipBlindPhaseIfAnyZeroChip();

        await broadcaster.BroadcastStateAsync(table, ct: ct);
        await broadcaster.SendHandsAsync(activeSeats, ct);

        // NormalBet may start with a 0-chip player (ante exactly exhausted) — auto-Svetlo if so
        await svetlo.TryHandleAutoSvetloAsync(table, round, table.Id, ct);
    }
}

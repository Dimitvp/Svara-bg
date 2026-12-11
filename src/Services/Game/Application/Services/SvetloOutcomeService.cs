using Microsoft.AspNetCore.SignalR;
using Svara.Game.Application.Dtos;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.ValueObjects;
using Svara.Game.Hubs;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class SvetloOutcomeService(
    ITableManager tables,
    IHandScorer handScorer,
    IRoundEventPublisher publisher,
    IHubContext<GameHub> hubContext,
    ITableBroadcaster broadcaster,
    ITableSettlementService settlement,
    ISvarkaTimeoutService svarkaTimeout) : ISvetloOutcomeService
{
    public async Task<bool> TryHandleAutoSvetloAsync(Table table, Round round, TableId tableId, CancellationToken ct = default)
    {
        // A6: a mid-blind 0-chip event (own blind bet exhausted the stack) takes priority — it
        // voids the hand's blind sub-round with a refund. No-op when Phase isn't BlindBet.
        var autoSvetloIds = round.TryAutoSvetloFromBlind();
        if (autoSvetloIds.Count == 0)
            autoSvetloIds = round.TryAutoSvetlo();
        if (autoSvetloIds.Count == 0) return false;

        tables.StoreSvetloPlayerIds(tableId, autoSvetloIds);

        // Broadcast LightBet state BEFORE resolving so clients see every revealed hand — including
        // every player who hit 0 chips in this same pass, not just the one that triggers resolution.
        await broadcaster.BroadcastStateAsync(table, ct: ct);

        // Any newly-declared Light player can trigger resolution: ResolveSvetloOutcome looks at
        // every Light seat and reports back whichever hand actually became the reference.
        var outcome = round.ResolveSvetloOutcome(autoSvetloIds[0], table.Rules);

        await HandleSvetloOutcomeAsync(table, round, tableId, outcome.SvetloPlayerId, outcome, ct);
        return true;
    }

    public async Task HandleSvetloOutcomeAsync(
        Table table, Round round, TableId tableId,
        PlayerId svetloPlayerId, SvetloOutcome outcome, CancellationToken ct = default)
    {
        // Clear Svetlo tracking by default; only the Svarka branch restores it.
        tables.StoreSvetloPlayerIds(tableId, null);

        switch (outcome.Type)
        {
            // ── Case A: Svetlo player wins — nobody beat them ─────────────────
            case SvetloOutcomeType.SvetloWins:
            {
                var winner  = table.Seats.First(s => s.PlayerId == outcome.WinnerId!.Value);
                var potSize = round.Pot.Total;
                round.AwardPot([winner]);
                await settlement.RecordStacksAsync(table);

                var svarkaChain     = tables.GetAndResetSvarkaCount(tableId);
                var winningHand     = handScorer.Score(winner.Hand!, table.Rules);
                tables.AddRoundHistory(tableId, winner.DisplayName, winningHand.Type.ToString(), potSize, (double)winningHand.Score);
                var syntheticResult = new Domain.ValueObjects.ShowdownResult([outcome.WinnerId!.Value], winningHand);
                if (RoundCompletedEventFactory.Create(table, round, syntheticResult, svarkaChain, handScorer) is { } completed)
                    await publisher.PublishRoundCompletedAsync(completed, ct);

                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("RoundResult", new
                {
                    tableId           = tableId.Value.ToString(),
                    winnerNames       = new[] { winner.DisplayName },
                    winnerIds         = new[] { winner.PlayerId.Value.ToString() },
                    pot               = potSize,
                    winnerCombination = winningHand.Type.ToString(),
                    winnerScore       = (double)winningHand.Score,
                    isSvarka          = false,
                }, ct);
                await broadcaster.BroadcastStateAsync(table, ct: ct);
                break;
            }

            // ── Cases B1 / F(1 beater): one beater, instant win ───────────────
            case SvetloOutcomeType.SingleWinner:
            {
                var winner   = table.Seats.First(s => s.PlayerId == outcome.WinnerId!.Value);
                var potSize  = round.Pot.Total;
                // Collect hands before AwardPot so seats are still populated.
                var svetloSeatSW = table.Seats.FirstOrDefault(s => s.PlayerId == svetloPlayerId);
                var revealedHandsSW = new[]
                {
                    svetloSeatSW is not null ? BuildRevealedHand(svetloSeatSW) : null,
                    BuildRevealedHand(winner),
                }.Where(h => h is not null).ToArray();
                round.AwardPot([winner]);
                await settlement.RecordStacksAsync(table);

                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("SvetloEliminated", new
                {
                    tableId             = tableId.Value.ToString(),
                    svetloPlayerId      = svetloPlayerId.Value.ToString(),
                    continuingPlayerIds = new[] { winner.PlayerId.Value.ToString() },
                    reason              = "Beats",
                    revealedHands       = revealedHandsSW,
                }, ct);

                var svarkaChain     = tables.GetAndResetSvarkaCount(tableId);
                var winningHand     = winner.Hand is not null ? handScorer.Score(winner.Hand, table.Rules) : null;
                tables.AddRoundHistory(
                    tableId,
                    winner.DisplayName,
                    winningHand?.Type.ToString() ?? string.Empty,
                    potSize,
                    (double)(winningHand?.Score ?? 0m));
                if (winningHand is not null)
                {
                    var syntheticResult = new Domain.ValueObjects.ShowdownResult([outcome.WinnerId!.Value], winningHand);
                    if (RoundCompletedEventFactory.Create(table, round, syntheticResult, svarkaChain, handScorer) is { } completed)
                        await publisher.PublishRoundCompletedAsync(completed, ct);
                }

                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("RoundResult", new
                {
                    tableId           = tableId.Value.ToString(),
                    winnerNames       = new[] { winner.DisplayName },
                    winnerIds         = new[] { winner.PlayerId.Value.ToString() },
                    pot               = potSize,
                    winnerCombination = winningHand?.Type.ToString(),
                    winnerScore       = winningHand is not null ? (double?)winningHand.Score : null,
                    isSvarka          = false,
                }, ct);
                await broadcaster.BroadcastStateAsync(table, ct: ct);
                break;
            }

            // ── Cases B2 / C / F(≥2): multiple beaters → resume normal betting ─
            case SvetloOutcomeType.NormalContinue:
            {
                // Reveal only the Svetlo player's hand — continuing players keep cards hidden.
                var svetloSeatNC    = table.Seats.FirstOrDefault(s => s.PlayerId == svetloPlayerId);
                var revealedHandsNC = svetloSeatNC is not null
                    ? new[] { BuildRevealedHand(svetloSeatNC) }
                    : Array.Empty<object>();
                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("SvetloEliminated", new
                {
                    tableId             = tableId.Value.ToString(),
                    svetloPlayerId      = svetloPlayerId.Value.ToString(),
                    continuingPlayerIds = outcome.ContinuingPlayerIds!
                        .Select(id => id.Value.ToString()).ToList(),
                    reason        = "Beats",
                    revealedHands = revealedHandsNC,
                }, ct);

                // One of the continuing beaters may have 0 chips — chain into another auto-Svetlo
                // cycle. Bounded by table size (each cycle eliminates at least one seat), and
                // covered by RoundTests.ChainedAutoSvetlo_Depth2/Depth3 (B8/B9).
                if (!await TryHandleAutoSvetloAsync(table, round, tableId, ct))
                    await broadcaster.BroadcastStateAsync(table, ct: ct);
                break;
            }

            // ── Cases D / E: tie → Svarka in Svetlo mode ─────────────────────
            case SvetloOutcomeType.Svarka:
            {
                var winnerIds = outcome.SvarkaPlayerIds!.Select(id => id.Value.ToString()).ToList();
                tables.StoreSvarkaWinners(tableId, winnerIds);
                svarkaTimeout.Arm(table);
                // Keep Svetlo mode for next round — store EVERY tied Light player (reference +
                // tied challengers), not just the reference, so the continuation reveals all of
                // them again instead of silently reverting the others to Active (C2/C3 fix).
                tables.StoreSvetloPlayerIds(tableId, outcome.SvarkaPlayerIds);

                var svarkaSeats = outcome.SvarkaPlayerIds!
                    .Select(id => table.Seats.FirstOrDefault(s => s.PlayerId == id))
                    .Where(s => s is not null)
                    .Select(s => s!)
                    .ToList();

                var revealedHandsSvarka = svarkaSeats
                    .Select(BuildRevealedHand)
                    .ToArray();

                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("SvetloSvarka", new
                {
                    tableId          = tableId.Value.ToString(),
                    tiedPlayerIds    = winnerIds,
                    potAmount        = outcome.PotAmount,
                    entryFee         = outcome.EntryFee,
                    svetloPlayerId   = svetloPlayerId.Value.ToString(),
                    participantCount = outcome.SvarkaPlayerIds!.Count,
                    revealedHands    = revealedHandsSvarka,
                }, ct);

                // Without this, the frontend never learns the round ended in a tie for this path —
                // no result overlay, no Svarka celebration animation (dancing chechak mascot).
                await hubContext.Clients.Group(GroupName(tableId)).SendAsync("RoundResult", new
                {
                    tableId     = tableId.Value.ToString(),
                    winnerNames = svarkaSeats.Select(s => s.DisplayName).ToList(),
                    winnerIds,
                    pot         = outcome.PotAmount,
                    isSvarka    = true,
                }, ct);

                await broadcaster.BroadcastStateAsync(table, winnerIds, ct);

                // Invite non-tied seated players to decide whether to buy into the svarka.
                // Without this, only the tied players and the Svetlo player can ever continue —
                // no other seated player is ever asked, mirroring RoundCompletionService's normal-tie path.
                var tiedIds = outcome.SvarkaPlayerIds!.ToHashSet();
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
                            entryFee       = outcome.EntryFee,
                            timeoutSeconds = GameLimits.SvarkaJoinTimeoutSeconds,
                        }, ct);
                }
                break;
            }
        }
    }

    private static object BuildRevealedHand(Seat seat) => new
    {
        playerId = seat.PlayerId.Value.ToString(),
        cards    = seat.Hand?.Select(CardDto.From) ?? Enumerable.Empty<CardDto>(),
    };

    private static string GroupName(TableId tableId) => tableId.Value.ToString();
}

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class TurnTimeoutService(
    ITableManager tables,
    IServiceScopeFactory scopeFactory,
    ILogger<TurnTimeoutService> logger) : ITurnTimeoutService
{
    private readonly ConcurrentDictionary<TableId, (PlayerId ActorId, RoundPhase Phase)> _armed = new();

    public void Sync(Table table)
    {
        var tableId = table.Id;
        var round   = table.CurrentRound;
        var actorId = round?.CurrentActorId;
        var phase   = round?.Phase;

        var isBettingDecision = actorId.HasValue && phase is RoundPhase.BlindBet or RoundPhase.NormalBet;
        if (!isBettingDecision)
        {
            if (_armed.TryRemove(tableId, out _))
                tables.CancelTurnToken(tableId);
            return;
        }

        var key = (ActorId: actorId!.Value, Phase: phase!.Value);
        if (_armed.TryGetValue(tableId, out var current) && current == key)
            return; // same actor still deciding — leave their clock running

        _armed[tableId] = key;
        var ct = tables.GetOrCreateTurnToken(tableId);

        _ = Task.Run(() => WatchAsync(tableId, key.ActorId, key.Phase, ct), ct);
    }

    private async Task WatchAsync(TableId tableId, PlayerId actorId, RoundPhase phase, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(GameLimits.TurnActionTimeoutSeconds), ct);

            logger.LogInformation(
                "Turn-action timeout elapsed for player {PlayerId} at table {TableId} (phase {Phase}).",
                actorId, tableId, phase);

            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ITurnTimeoutHandler>();
            await handler.HandleTimeoutAsync(tableId, actorId, phase);

            // Catch-all for a table that hangs: the timeout is the last thing that moves a turn
            // nobody takes, so if the same player is still to act, the table is stuck.
            if (tables.FindTable(tableId)?.CurrentRound is { } round
                && round.Phase == phase && round.CurrentActorId == actorId)
                logger.LogError(
                    "Table stuck: the turn-action timeout for player {PlayerId} at table {TableId} (phase {Phase}) did not move the game on.",
                    actorId, tableId, phase);
        }
        catch (OperationCanceledException)
        {
            // The actor acted (or the round moved on) before the deadline — expected.
        }
        catch (Exception ex)
        {
            // BUG-6 precedent: this runs on a detached Task — a failing handler must not vanish silently.
            logger.LogError(ex,
                "Turn-action timeout handling failed for player {PlayerId} at table {TableId}.",
                actorId, tableId);
        }
        finally
        {
            // Only clear the bookkeeping entry if it still points at THIS watch — HandleTimeoutAsync
            // may have already re-armed the next actor's timer (setting a new entry) before this
            // finally block runs, and an unconditional remove would wrongly erase that.
            ((ICollection<KeyValuePair<TableId, (PlayerId ActorId, RoundPhase Phase)>>)_armed)
                .Remove(new KeyValuePair<TableId, (PlayerId ActorId, RoundPhase Phase)>(tableId, (actorId, phase)));
        }
    }
}

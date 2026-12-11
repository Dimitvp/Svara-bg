using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Same shape as <see cref="TurnTimeoutService"/>: one detached clock per table, re-validated when
/// it fires. The Svarka is identified by its round — a continuation starts a new round, so a clock
/// armed for an older Svarka never acts on a newer one.
/// </summary>
public sealed class SvarkaTimeoutService(
    ITableManager tables,
    IServiceScopeFactory scopeFactory,
    ILogger<SvarkaTimeoutService> logger,
    TimeSpan? delay = null) : ISvarkaTimeoutService
{
    private readonly TimeSpan _delay = delay ?? TimeSpan.FromSeconds(GameLimits.SvarkaAutoContinueSeconds);
    private readonly ConcurrentDictionary<TableId, CancellationTokenSource> _clocks = new();

    public void Arm(Table table)
    {
        if (table.CurrentRound is not { Phase: RoundPhase.Svarka } svarkaRound) return;

        var clock = new CancellationTokenSource();
        CancellationTokenSource? previous = null;
        _clocks.AddOrUpdate(table.Id, clock, (_, old) => { previous = old; return clock; });
        Stop(previous);

        _ = Task.Run(() => WatchAsync(table.Id, svarkaRound, clock), CancellationToken.None);
    }

    public void Cancel(TableId tableId)
    {
        if (_clocks.TryRemove(tableId, out var clock))
            Stop(clock);
    }

    private static void Stop(CancellationTokenSource? clock)
    {
        try { clock?.Cancel(); }
        catch (ObjectDisposedException) { /* its watch already finished */ }
    }

    private async Task WatchAsync(TableId tableId, Round svarkaRound, CancellationTokenSource clock)
    {
        try
        {
            await Task.Delay(_delay, clock.Token);

            var table = tables.FindTable(tableId);
            if (table is null) return;

            await using var scope = scopeFactory.CreateAsyncScope();
            var continuation = scope.ServiceProvider.GetRequiredService<ISvarkaContinuationService>();
            if (await continuation.ContinueAsync(table, svarkaRound, [], CancellationToken.None))
                logger.LogInformation("Svarka at table {TableId} continued by the server: no tied player did within {Seconds} s",
                    tableId.Value, _delay.TotalSeconds);
        }
        catch (OperationCanceledException)
        {
            // Continued by a tied player, or the round or table ended — expected.
        }
        catch (Exception ex)
        {
            // Runs on a detached task: a failure must not vanish silently.
            logger.LogError(ex, "Automatic Svarka continuation failed at table {TableId}", tableId.Value);
        }
        finally
        {
            ((ICollection<KeyValuePair<TableId, CancellationTokenSource>>)_clocks)
                .Remove(new KeyValuePair<TableId, CancellationTokenSource>(tableId, clock));
            clock.Dispose();
        }
    }
}

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class DisconnectGracePeriodService(
    IServiceScopeFactory scopeFactory,
    ILogger<DisconnectGracePeriodService> logger) : IDisconnectGracePeriodService
{
    private readonly ConcurrentDictionary<PlayerId, CancellationTokenSource> _timers = new();

    public void StartGracePeriod(PlayerId playerId, TableId tableId, int seconds = GameLimits.DisconnectGracePeriodSeconds)
    {
        CancelGracePeriod(playerId);

        var cts = new CancellationTokenSource();
        _timers[playerId] = cts;

        logger.LogInformation("Disconnect grace period started for player {PlayerId} at table {TableId} ({Seconds}s).",
            playerId, tableId, seconds);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), cts.Token);

                logger.LogInformation("Disconnect grace period expired for player {PlayerId} at table {TableId}.",
                    playerId, tableId);

                await using var scope = scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<IDisconnectTimeoutHandler>();
                await handler.HandleTimeoutAsync(playerId, tableId);
            }
            catch (OperationCanceledException)
            {
                // Player reconnected — grace period was cancelled intentionally.
            }
            catch (Exception ex)
            {
                // BUG-6: detached Task — a failing timeout handler must not vanish silently.
                logger.LogError(ex,
                    "Disconnect timeout handling failed for player {PlayerId} at table {TableId}.",
                    playerId, tableId);
            }
            finally
            {
                if (_timers.TryRemove(playerId, out var removed))
                    removed.Dispose();
            }
        }, cts.Token);
    }

    public void CancelGracePeriod(PlayerId playerId)
    {
        if (!_timers.TryRemove(playerId, out var cts))
            return;

        logger.LogInformation("Disconnect grace period cancelled for player {PlayerId}.", playerId);

        cts.Cancel();
        cts.Dispose();
    }

    public bool IsActive(PlayerId playerId) => _timers.ContainsKey(playerId);
}

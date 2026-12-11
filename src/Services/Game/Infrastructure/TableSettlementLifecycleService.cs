using Svara.Game.Application.Services;

namespace Svara.Game.Infrastructure;

/// <summary>
/// Hooks table settlement into the host's lifecycle.
/// <list type="bullet">
/// <item>StartingAsync — before the server accepts connections — pays out what a crashed process left.</item>
/// <item>An ApplicationStopping callback tells seated players the server is restarting. It has to be
/// that early: on SIGTERM the host fires ApplicationStopping first, and SignalR closes every
/// connection from its own ApplicationStopping callback. Callbacks run in reverse registration order,
/// so registering ours in StartedAsync (after SignalR's) makes it run first.</item>
/// <item>StoppingAsync then voids every hand and pays every seat, asynchronously and bounded.</item>
/// </list>
/// </summary>
public sealed class TableSettlementLifecycleService(
    ITableSettlementService settlement,
    ISessionService sessions,
    IHostApplicationLifetime lifetime,
    ILogger<TableSettlementLifecycleService> logger) : IHostedLifecycleService
{
    private readonly CancellationTokenSource _stopping = new();
    private Task _orphanRetries = Task.CompletedTask;

    /// <summary>
    /// A fresh process has no tables: pay out whatever a previous one left in the seat escrow, then
    /// drop every table lock (each points at a table that no longer exists).
    /// </summary>
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var unpaid = await TryPayOutOrphanedEscrowAsync(cancellationToken);
        try
        {
            await sessions.ReleaseAllAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not release stale table locks — players may be told they are at another table");
        }

        // Identity may still be starting (e.g. after a server reboot): keep trying in the background.
        if (unpaid != 0)
            _orphanRetries = RetryOrphanedEscrowAsync(_stopping.Token);
    }

    public async Task StoppingAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(GameLimits.ShutdownSettlementTimeout);
        await settlement.SettleAllTablesAsync(bounded.Token);
    }

    public Task StopAsync(CancellationToken cancellationToken) => _orphanRetries;

    public Task StartAsync(CancellationToken cancellationToken)   => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStopping.Register(settlement.AnnounceShutdown);
        return Task.CompletedTask;
    }

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>How many entries are still unpaid; -1 when the escrow could not be read at all.</summary>
    private async Task<int> TryPayOutOrphanedEscrowAsync(CancellationToken ct)
    {
        try
        {
            return await settlement.PayOutOrphanedEscrowAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Seat escrow unreadable — chips left by a crash cannot be paid out yet");
            return -1;
        }
    }

    private async Task RetryOrphanedEscrowAsync(CancellationToken ct)
    {
        try
        {
            do await Task.Delay(GameLimits.OrphanedEscrowRetryInterval, ct);
            while (await TryPayOutOrphanedEscrowAsync(ct) != 0);
            logger.LogInformation("All seats left by the previous Game process are paid out");
        }
        catch (OperationCanceledException)
        {
            // Shutting down; whatever is left is retried at the next start.
        }
    }
}

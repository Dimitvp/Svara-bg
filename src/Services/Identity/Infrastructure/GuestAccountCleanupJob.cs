using Svara.Identity.Application.Services;

namespace Svara.Identity.Infrastructure;

// Runs GuestAccountCleaner nightly so trial rows don't accumulate forever.
internal sealed class GuestAccountCleanupJob : BackgroundService
{
    private readonly IServiceScopeFactory           _scopes;
    private readonly ILogger<GuestAccountCleanupJob> _logger;

    public GuestAccountCleanupJob(IServiceScopeFactory scopes, ILogger<GuestAccountCleanupJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await WaitUntilNextMidnightUtcAsync(stoppingToken);
            if (stoppingToken.IsCancellationRequested) break;

            _logger.LogInformation("Guest account cleanup started.");
            try
            {
                using var scope = _scopes.CreateScope();
                var removed = await scope.ServiceProvider.GetRequiredService<GuestAccountCleaner>()
                    .RemoveStaleGuestsAsync(stoppingToken);
                _logger.LogInformation("Guest account cleanup completed: {Count} removed.", removed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Guest account cleanup failed.");
            }
        }
    }

    private static async Task WaitUntilNextMidnightUtcAsync(CancellationToken ct)
    {
        var now   = DateTime.UtcNow;
        var next  = now.Date.AddDays(1);
        var delay = next - now;
        await Task.Delay(delay, ct);
    }
}

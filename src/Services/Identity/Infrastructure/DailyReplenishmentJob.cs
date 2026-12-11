using Svara.Identity.Application;

namespace Svara.Identity.Infrastructure;

internal sealed class DailyReplenishmentJob : BackgroundService
{
    private readonly IServiceScopeFactory              _scopes;
    private readonly ILogger<DailyReplenishmentJob>    _logger;

    public DailyReplenishmentJob(IServiceScopeFactory scopes, ILogger<DailyReplenishmentJob> logger)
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

            _logger.LogInformation("Daily chip replenishment started.");
            try
            {
                using var scope   = _scopes.CreateScope();
                var service       = scope.ServiceProvider.GetRequiredService<IReplenishmentService>();
                await service.RunDailyReplenishmentAsync(stoppingToken);
                _logger.LogInformation("Daily chip replenishment completed.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Daily chip replenishment failed.");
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

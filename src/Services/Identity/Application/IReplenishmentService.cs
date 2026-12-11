namespace Svara.Identity.Application;

public interface IReplenishmentService
{
    Task RunDailyReplenishmentAsync(CancellationToken ct);
    Task RunDailyReplenishmentForUserAsync(string userId, CancellationToken ct);
}

using Microsoft.EntityFrameworkCore;

namespace Svara.Admin.Infrastructure.Data;

// Runs after host start so dotnet-ef tooling never executes migration logic.
public sealed class MigrationHostedService : IHostedService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<MigrationHostedService> _logger;

    public MigrationHostedService(IServiceProvider services, ILogger<MigrationHostedService> logger)
    {
        _services = services;
        _logger   = logger;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
            await db.Database.MigrateAsync(ct);

            var seeder = scope.ServiceProvider.GetRequiredService<AdminDataSeeder>();
            await seeder.SeedAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Admin database migration/seeding failed. Service will not start correctly.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Svara.Identity.Data;

// Runs after host start so dotnet-ef tooling never executes migration logic.
public sealed class MigrationHostedService : IHostedService
{
    private readonly IServiceProvider                 _services;
    private readonly IWebHostEnvironment              _env;
    private readonly ILogger<MigrationHostedService> _logger;

    public MigrationHostedService(
        IServiceProvider services,
        IWebHostEnvironment env,
        ILogger<MigrationHostedService> logger)
    {
        _services = services;
        _env      = env;
        _logger   = logger;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync(ct);
            await DataSeeder.SeedAsync(scope.ServiceProvider, _env);
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Identity database migration/seed failed — service will not start correctly.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

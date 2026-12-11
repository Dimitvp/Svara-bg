using Microsoft.EntityFrameworkCore;

namespace Svara.Chat.Infrastructure.Data;

// Runs after host start so dotnet-ef tooling never executes migration logic.
public sealed class MigrationHostedService : IHostedService
{
    private readonly IServiceProvider                _services;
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
            var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
            await db.Database.MigrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Chat database migration failed — service will not start correctly.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

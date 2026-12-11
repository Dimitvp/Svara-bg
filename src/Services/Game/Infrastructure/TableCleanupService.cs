using Microsoft.AspNetCore.SignalR;
using Svara.Game.Application.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Game.Hubs;

namespace Svara.Game.Infrastructure;

/// <summary>
/// Periodically removes player-created tables that have been empty for 30 minutes.
/// House tables are never touched.
/// </summary>
internal sealed class TableCleanupService : BackgroundService
{
    private static readonly TimeSpan IdleTimeout    = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan CheckInterval  = TimeSpan.FromMinutes(5);

    private readonly ITableManager          _tables;
    private readonly IHubContext<GameHub>   _hub;
    private readonly ILogger<TableCleanupService> _logger;

    public TableCleanupService(
        ITableManager tables,
        IHubContext<GameHub> hub,
        ILogger<TableCleanupService> logger)
    {
        _tables = tables;
        _hub    = hub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(CheckInterval, stoppingToken);

            var stale = _tables.GetTablesEmptyFor(IdleTimeout);
            foreach (var table in stale)
            {
                _logger.LogInformation(
                    "Auto-deleting stale empty table {TableId} (empty for >{Timeout} min)",
                    table.Id.Value, IdleTimeout.TotalMinutes);

                _tables.DeleteTable(table.Id);
                await _hub.Clients
                    .Group(table.Id.Value.ToString())
                    .SendAsync("TableDeleted", table.Id.Value.ToString(), stoppingToken);
            }
        }
    }
}

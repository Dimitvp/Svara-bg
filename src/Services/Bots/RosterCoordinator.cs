using Microsoft.Extensions.Options;
using Svara.Bots.Admin;
using Svara.Bots.Auth;
using Svara.Bots.Game;

namespace Svara.Bots;

/// <summary>
/// Looks at the bots' house tables every few seconds and tells each <see cref="TableRoster"/> how many
/// people sit there, which decides how many of its bots should. One cheap <c>GET /tables</c> covers
/// every table. When the admin panel is configured, it also reports the tables there and applies
/// the per-table limits admins set (the last known ones stay in force while Admin is unreachable).
/// </summary>
internal sealed class RosterCoordinator(
    IReadOnlyList<TableRoster> rosters,
    BotAuthenticator authenticator,
    GameLobbyClient lobby,
    AdminSyncClient admin,
    IOptions<BotOptions> options,
    TimeProvider time,
    ILogger<RosterCoordinator> logger)
{
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        // Any bot's token will do to read the table list; the first one's is reused from the cache.
        var reader = rosters[0].Accounts[0];

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var token  = await authenticator.GetTokenAsync(reader, stoppingToken);
                var tables = await lobby.GetTablesAsync(token.AccessToken, stoppingToken);
                await SyncWithAdminAsync(tables, stoppingToken);
                Apply(tables);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Game restarting or unreachable: keep the rosters as they are and look again.
                logger.LogDebug(ex, "Could not read the tables; keeping the bot rosters as they are.");
            }

            try { await Task.Delay(options.Value.RosterPollInterval, time, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    // Limits first, then people: with a limit of 0 no bot sits down even for a moment.
    private async Task SyncWithAdminAsync(IReadOnlyList<TableSummary> tables, CancellationToken ct)
    {
        if (!options.Value.AdminSyncEnabled) return;
        try
        {
            ApplyLimits(await admin.SyncAsync(Reports(tables), ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not sync with the admin panel; keeping the last known bot limits.");
        }
    }

    internal IReadOnlyList<BotTableReport> Reports(IEnumerable<TableSummary> tables)
    {
        var list = tables.ToList();
        return rosters.Select(roster =>
        {
            var table = GameLobbyClient.PickHouseTable(list, roster.TableName);
            return new BotTableReport(roster.TableName, roster.Accounts.Count,
                table?.HumansSeated ?? 0, table?.BotsSeated ?? 0);
        }).ToList();
    }

    internal void ApplyLimits(IEnumerable<BotTableLimit> limits)
    {
        foreach (var limit in limits)
        {
            var roster = rosters.FirstOrDefault(r => r.TableName == limit.TableName);
            if (roster is null || roster.Limit == limit.MaxBots) continue;
            roster.SetLimit(limit.MaxBots);
            logger.LogInformation("{Table}: the admin panel allows {Limit} bot(s).", roster.TableName, roster.Limit);
        }
    }

    internal void Apply(IEnumerable<TableSummary> tables)
    {
        var list = tables.ToList();
        foreach (var roster in rosters)
        {
            // A table that isn't there (Game still starting) changes nothing.
            if (GameLobbyClient.PickHouseTable(list, roster.TableName) is not { } table) continue;

            var before = roster.Desired;
            roster.SetHumans(table.HumansSeated);
            if (roster.Desired != before)
                logger.LogInformation("{Table}: {Humans} player(s) seated, {Bots} bot(s) wanted.",
                    roster.TableName, table.HumansSeated, roster.Desired);
        }
    }
}

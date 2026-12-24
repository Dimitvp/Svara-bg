using Microsoft.Extensions.Options;
using Svara.Bots.Admin;
using Svara.Bots.Auth;
using Svara.Bots.Game;
using Svara.Bots.Play;
using Svara.Shared.Domain.Services;

namespace Svara.Bots;

/// <summary>
/// Runs the bots while they are enabled: one <see cref="TableRoster"/> per configured table,
/// one <see cref="RosterCoordinator"/> that keeps the rosters in line with the people seated, and one
/// <see cref="BotSession"/> per bot account.
/// </summary>
internal sealed class BotsWorker(
    IOptions<BotOptions> options,
    BotAuthenticator authenticator,
    BotRefillClient refill,
    GameLobbyClient lobby,
    AdminSyncClient admin,
    IHandScorer scorer,
    TimeProvider time,
    ILoggerFactory loggerFactory,
    ILogger<BotsWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var bots = options.Value;
        if (!bots.Enabled)
        {
            logger.LogInformation("Bots are disabled (Bots:Enabled=false); nothing to run.");
            return Task.CompletedTask;
        }

        var rosters = bots.Tables.Select(t => new TableRoster(t.Name!, t.Accounts, t.Create)).ToList();
        logger.LogInformation("Starting bots for {Tables}. Admin panel limits: {AdminSync}.", string.Join("; ", rosters.Select(r =>
            $"{r.TableName}: {string.Join(", ", r.Accounts.Select((a, i) => $"{a} ({BotStyle.ForSeat(i).Name})"))}")),
            bots.AdminSyncEnabled ? "on" : "off");

        var coordinator = new RosterCoordinator(
            rosters, authenticator, lobby, admin, options, time, loggerFactory.CreateLogger<RosterCoordinator>());

        // Sign-ins are spaced out by LoginThrottle, so the sessions can all start at once.
        // Each bot plays its own style: a mix at every table (BotStyle.ForSeat).
        var sessions = SignInOrder(rosters).Select(seat =>
            new BotSession(seat.Account, seat.Roster, authenticator, refill, lobby,
                    new ThresholdStrategy(scorer, Random.Shared, BotStyle.ForSeat(seat.Index)), options, time,
                    loggerFactory.CreateLogger<BotSession>())
                .RunAsync(stoppingToken));

        return Task.WhenAll(sessions.Prepend(coordinator.RunAsync(stoppingToken)));
    }

    /// <summary>
    /// Every table's first bot, then every table's second, and so on. LoginThrottle lets about four
    /// bots a minute in, so after a restart all tables start playing early instead of one by one.
    /// </summary>
    internal static IEnumerable<(TableRoster Roster, string Account, int Index)> SignInOrder(IEnumerable<TableRoster> rosters) =>
        rosters.SelectMany(roster => roster.Accounts.Select((account, index) => (Roster: roster, Account: account, Index: index)))
               .OrderBy(seat => seat.Index);
}

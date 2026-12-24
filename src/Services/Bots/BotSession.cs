using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Options;
using Svara.Bots.Auth;
using Svara.Bots.Game;
using Svara.Bots.Play;

namespace Svara.Bots;

/// <summary>
/// One bot account at its table. While its <see cref="TableRoster"/> wants it seated it signs in,
/// tops its account up, finds the table by name (or creates it, if it is the owner) and joins; it sits down again whenever it loses
/// the seat (Game restart, table gone, connection lost for good), and gets up between hands when
/// people need the room. On shutdown it leaves the table, so its chips go back.
/// The playing itself is <see cref="BotTableAgent"/>'s.
/// </summary>
internal sealed class BotSession(
    string account,
    TableRoster roster,
    BotAuthenticator authenticator,
    BotRefillClient refill,
    GameLobbyClient lobby,
    IBotStrategy strategy,
    IOptions<BotOptions> options,
    TimeProvider time,
    ILogger<BotSession> logger)
{
    private static readonly TimeSpan LeaveTimeout = TimeSpan.FromSeconds(5);

    private readonly BotOptions _options = options.Value;

    public string Account => account;

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await roster.WaitUntilWantedAsync(account, stoppingToken);
                var (reason, byChoice) = await SitUntilUnseatedAsync(stoppingToken);
                failures = 0;
                if (byChoice)
                    logger.LogInformation("Bot {Account} left {Table} ({Reason}).", account, roster.TableName, reason);
                else
                    logger.LogWarning("Bot {Account} lost its seat at {Table} ({Reason}).", account, roster.TableName, reason);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (BotLoginRejectedException ex)
            {
                // Wrong secret or password, or the account doesn't exist: retrying fast won't help,
                // and every attempt spends Identity's per-IP token budget.
                logger.LogError(ex, "Bot {Account} cannot sign in; retrying in {Delay}.", account, RejectedRetry);
                await DelayAsync(RejectedRetry, stoppingToken);
                continue;
            }
            catch (Exception ex)
            {
                failures++;
                logger.LogWarning(ex, "Bot {Account} could not sit down (attempt {Attempt}).", account, failures);
            }

            await DelayAsync(RetryDelay(failures), stoppingToken);
        }
    }

    internal static readonly TimeSpan RejectedRetry = TimeSpan.FromMinutes(10);

    /// <summary>5 s, 10 s, 20 s, 40 s, then every 60 s — plus up to 25% jitter so bots don't retry in step.</summary>
    internal static TimeSpan RetryDelay(int failures, double jitter = -1)
    {
        var baseSeconds = Math.Min(60, 5 * Math.Pow(2, Math.Max(0, failures - 1)));
        var spread      = jitter >= 0 ? jitter : Random.Shared.NextDouble();
        return TimeSpan.FromSeconds(baseSeconds * (1 + 0.25 * spread));
    }

    /// <summary>Sits until the seat is lost, or given up by choice (<c>byChoice</c>: room for people, a re-buy).</summary>
    private async Task<(string Reason, bool ByChoice)> SitUntilUnseatedAsync(CancellationToken ct)
    {
        var token = await authenticator.GetTokenAsync(account, ct);
        var refilled = await refill.RefillAsync(account, token.PlayerId, ct);

        var unseated = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var byChoice = false;
        await using var connection = BuildConnection();
        await connection.StartAsync(ct);
        var table = await FindOrCreateTableAsync(connection, token.AccessToken, ct);

        using var agent = new BotTableAgent(
            account, token.PlayerId.ToString(), new HubTableActions(connection, table.TableId), strategy,
            time, Random.Shared,
            isWanted: () => roster.IsWanted(account),
            requestLeave: reason => { byChoice = true; unseated.TrySetResult(reason); },
            logger);
        Listen(connection, table.TableId, token.PlayerId.ToString(), agent, unseated);

        void OnRosterChanged() => agent.ReconsiderSeat();
        roster.Changed += OnRosterChanged;
        try
        {
            var buyIn = table.AnteAmount * _options.BuyInAntes;
            await connection.InvokeAsync("JoinTable", table.TableId, buyIn, refilled?.AvatarUrl, null, null, null, ct);
            logger.LogInformation("Bot {Account} sat at {Table} ({TableId}) with {BuyIn} chips.",
                account, table.Name, table.TableId, buyIn);

            try
            {
                var reason = await unseated.Task.WaitAsync(ct);
                // Given up by choice: leave properly, so the chips go back and the seat frees at once.
                if (byChoice) await LeaveAsync(connection, table.TableId);
                return (reason, byChoice);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await LeaveAsync(connection, table.TableId);
                throw;
            }
        }
        finally
        {
            roster.Changed -= OnRosterChanged;
        }
    }

    private async Task<TableSummary> FindOrCreateTableAsync(HubConnection connection, string accessToken, CancellationToken ct)
    {
        if (await FindTableAsync() is { } existing) return existing;

        if (roster.Create is { } rules && account == roster.Owner)
        {
            await connection.InvokeAsync("CreateTable", new CreateTableCommand(
                roster.TableName, rules.ThreeSevensVariant.ToString(), rules.TwoSevensEnabled,
                rules.MaxBlindCircles, rules.AnteAmount), ct);
            logger.LogInformation("Bot {Account} created {Table}.", account, roster.TableName);
            if (await FindTableAsync() is { } created) return created;
        }

        throw new InvalidOperationException($"Table '{roster.TableName}' not found.");

        async Task<TableSummary?> FindTableAsync() => roster.FindTable(await lobby.GetTablesAsync(accessToken, ct));
    }

    private HubConnection BuildConnection() =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(new Uri(_options.GameUrl!), "/gamehub"), http =>
                // Asked on every (re)connect: a fresh token whenever the cached one is near expiry.
                http.AccessTokenProvider = async () =>
                    (await authenticator.GetTokenAsync(account, CancellationToken.None)).AccessToken)
            .WithAutomaticReconnect()
            .Build();

    private void Listen(
        HubConnection connection, string tableId, string playerId, BotTableAgent agent,
        TaskCompletionSource<string> unseated)
    {
        var seated = false;
        connection.On<TableStateView>("TableUpdated", state =>
        {
            if (state.TableId != tableId) return;

            // The table's creator hears about it before it has sat down: only a seat it had can be lost.
            var hasSeat = state.Seats.Any(s => s.PlayerId == playerId);
            if (!hasSeat && !seated) return;
            seated = true;

            if (agent.State?.Phase != state.Phase)
                logger.LogDebug("Bot {Account}: table phase {Phase}, pot {Pot}.", account, state.Phase, state.Pot);
            agent.OnTableUpdated(state);

            // Kicked, or removed after a disconnect grace period ran out.
            if (!hasSeat)
                unseated.TrySetResult("no longer seated at the table");
        });

        connection.On<List<CardView>>("HandDealt", cards =>
        {
            agent.OnHandDealt(cards);
            logger.LogDebug("Bot {Account} was dealt {Cards}.", account, string.Join(" ", cards.Select(c => $"{c.Rank}-{c.Suit}")));
        });

        connection.On<RoundResultView>("RoundResult", result =>
            logger.LogDebug("Bot {Account}: hand won by {Winners} ({Pot}).", account, string.Join(", ", result.WinnerNames), result.Pot));

        connection.On<StartRoundRequestedView>("StartRoundRequested", agent.OnStartRoundRequested);
        connection.On<System.Text.Json.JsonElement>("StartRoundCancelled", _ => agent.OnStartRoundCancelled());
        connection.On<SvarkaJoinWindowView>("SvarkaJoinWindow", agent.OnSvarkaJoinWindow);

        connection.On("ServerRestarting", () => unseated.TrySetResult("Game is restarting"));

        connection.On<string>("TableDeleted", deleted =>
        {
            if (deleted == tableId) unseated.TrySetResult("table deleted");
        });

        // After a dropped socket SignalR reconnects on its own, but the new connection is not in the
        // table's group and holds no seat lock: RejoinTable restores both (F2), then the state.
        connection.Reconnected += async _ =>
        {
            try
            {
                await connection.InvokeAsync("RejoinTable", tableId);
                await connection.InvokeAsync("RequestTableState", tableId);
                logger.LogInformation("Bot {Account} reconnected and rejoined its table.", account);
            }
            catch (Exception ex)
            {
                unseated.TrySetResult($"rejoin after reconnect failed: {ex.Message}");
            }
        };

        connection.Closed += ex =>
        {
            unseated.TrySetResult($"connection closed{(ex is null ? "" : $": {ex.Message}")}");
            return Task.CompletedTask;
        };
    }

    private async Task LeaveAsync(HubConnection connection, string tableId)
    {
        using var timeout = new CancellationTokenSource(LeaveTimeout);
        try
        {
            await connection.InvokeAsync("LeaveTable", tableId, timeout.Token);
            logger.LogInformation("Bot {Account} left its table.", account);
        }
        catch (Exception ex)
        {
            // Game still pays the seat out after the disconnect grace period.
            logger.LogWarning(ex, "Bot {Account} could not leave its table cleanly.", account);
        }
    }

    private async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, time, ct); }
        catch (OperationCanceledException) { /* stopping */ }
    }
}

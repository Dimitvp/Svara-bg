using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Svara.Game.Application.Dtos;
using Svara.Game.Application.Services;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Game.Hubs;

[Authorize]
public sealed class GameHub : Hub
{
    private readonly ITableManager               _tables;
    private readonly ISessionService             _sessions;
    private readonly IRoundEventPublisher        _publisher;
    private readonly IHandScorer                 _handScorer;
    private readonly IIdentityChipsService       _chipsService;
    private readonly IBuyInService               _buyIn;
    private readonly IHubContext<GameHub>        _hubContext;
    private readonly IRoundCompletionService     _roundCompletion;
    private readonly IDisconnectGracePeriodService _gracePeriod;
    private readonly ISvetloOutcomeService       _svetlo;
    private readonly ITurnTimeoutService         _turnTimeout;
    private readonly ITableSettlementService     _settlement;
    private readonly ISvarkaContinuationService  _svarkaContinuation;
    private readonly ISvarkaTimeoutService       _svarkaTimeout;
    private readonly ITableBroadcaster           _broadcaster;
    private readonly ISeatSessionRecorder        _seatSessions;
    private readonly IRoundStarter               _roundStarter;
    private readonly IStartVoteService           _startVotes;

    public GameHub(
        ITableManager tables,
        ISessionService sessions,
        IRoundEventPublisher publisher,
        IHandScorer handScorer,
        IIdentityChipsService chipsService,
        IBuyInService buyIn,
        IHubContext<GameHub> hubContext,
        IRoundCompletionService roundCompletion,
        IDisconnectGracePeriodService gracePeriod,
        ISvetloOutcomeService svetlo,
        ITurnTimeoutService turnTimeout,
        ITableSettlementService settlement,
        ISvarkaContinuationService svarkaContinuation,
        ISvarkaTimeoutService svarkaTimeout,
        ITableBroadcaster broadcaster,
        ISeatSessionRecorder seatSessions,
        IRoundStarter roundStarter,
        IStartVoteService startVotes)
    {
        _tables          = tables;
        _sessions        = sessions;
        _publisher       = publisher;
        _handScorer      = handScorer;
        _chipsService    = chipsService;
        _buyIn           = buyIn;
        _hubContext      = hubContext;
        _roundCompletion = roundCompletion;
        _gracePeriod     = gracePeriod;
        _svetlo          = svetlo;
        _turnTimeout     = turnTimeout;
        _settlement      = settlement;
        _svarkaContinuation = svarkaContinuation;
        _svarkaTimeout   = svarkaTimeout;
        _broadcaster     = broadcaster;
        _seatSessions    = seatSessions;
        _roundStarter    = roundStarter;
        _startVotes      = startVotes;
    }

    public override async Task OnConnectedAsync()
    {
        _tables.RegisterConnection(Context.ConnectionId, GetPlayerId());
        await Groups.AddToGroupAsync(Context.ConnectionId, "lobby");
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        PlayerId playerId;
        try { playerId = GetPlayerId(); }
        catch { await base.OnDisconnectedAsync(exception); return; }

        _tables.RemoveConnection(Context.ConnectionId);

        var table = _tables.FindTableForPlayer(playerId);
        if (table is not null)
        {
            // Clear Redis immediately so the player can rejoin (same or different table)
            // before the grace period expires. The in-memory seat stays Disconnected.
            await _sessions.LeaveTableAsync(playerId);
            table.MarkDisconnected(playerId);
            await _broadcaster.BroadcastStateAsync(table);
            _gracePeriod.StartGracePeriod(playerId, table.Id);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task CreateTable(CreateTableRequest request)
    {
        TableRules rules;
        try
        {
            rules = TableRules.Create(
                request.ThreeSevensVariant,
                request.TwoSevensEnabled,
                request.MaxBlindCircles,
                request.AnteAmount,
                request.MaxPlayers,
                request.MaxBuyIn,
                request.CardRevealPolicy,
                request.AllowKibik);
        }
        catch (ArgumentException ex)
        {
            throw new HubException(ex.Message);
        }

        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да създават маси — регистрирай се.");

        var creatorId = GetPlayerId();

        var balance = await _chipsService.GetChipsAsync(creatorId, Context.ConnectionAborted);
        if (balance is not null && balance <= 0)
            throw new HubException("Нямаш достатъчно стотинки, за да създадеш маса.");

        try
        {
            _tables.AssertCanCreateTable(creatorId);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        var creatorName = GetDisplayName();
        var name = string.IsNullOrWhiteSpace(request.Name)
            ? ""
            : request.Name.Trim();
        // Every lobby visitor receives the name, so its length is capped like the form's.
        if (name.Length > GameLimits.TableNameMaxLength)
            throw new HubException($"Името на масата не може да надвишава {GameLimits.TableNameMaxLength} знака.");

        // A blank password means "public" — normalise it to null so table.Password stays null.
        var password = string.IsNullOrWhiteSpace(request.Password)
            ? null
            : request.Password.Trim();
        if (password?.Length > GameLimits.TablePasswordMaxLength)
            throw new HubException($"Паролата не може да надвишава {GameLimits.TablePasswordMaxLength} знака.");

        var table = _tables.CreateTable(rules, creatorId, creatorName, name, password);

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(table.Id));
        await _broadcaster.BroadcastStateAsync(table);
        await BroadcastPublicTablesUpdated();
    }

    public Task JoinTable(string tableId, decimal chips, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
        => JoinTableCore(tableId, chips, password: null, avatarUrl, offsetX, offsetY, zoom);

    public Task JoinTableWithPassword(string tableId, decimal chips, string password, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
        => JoinTableCore(tableId, chips, password, avatarUrl, offsetX, offsetY, zoom);

    private async Task JoinTableCore(string tableId, decimal chips, string? password, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        if (chips <= 0 || chips > GameLimits.MaxChipsPerBuyIn)
            throw new HubException("Стотинките трябва да са между 0.01 и 1 000 000.");

        var playerId      = GetPlayerId();
        var name          = GetDisplayName();
        var parsed        = ParseTableId(tableId);
        var table     = GetTable(tableId);

        // If the player's WebSocket dropped but their seat is still alive in the grace period,
        // treat a JoinTable call as a reconnect rather than a fresh buy-in (no chip deduction).
        // OnDisconnectedAsync already cleared the Redis session entry, so PerformRejoinAsync
        // re-acquires it itself — it does NOT still point to this table.
        var disconnectedSeat = table.FindSeat(playerId);
        if (disconnectedSeat?.Status == SeatStatus.Disconnected)
        {
            await PerformRejoinAsync(table, disconnectedSeat);
            return;
        }

        // Ban check
        if (table.IsBanned(playerId))
            throw new HubException("Забранен си от тази маса.");

        // Password check
        if (table.Password is not null &&
            !string.Equals(table.Password, password, StringComparison.Ordinal))
            throw new HubException("Грешна парола за маса.");

        // SEC-08 / E1: minimum buy-in (5× ante) is enforced by Table.Join itself — see below.

        // Enforce table's max buy-in cap when set by the creator
        if (table.Rules.MaxBuyIn.HasValue && chips > table.Rules.MaxBuyIn.Value)
            throw new HubException(
                $"Тази маса позволява максимум {table.Rules.MaxBuyIn.Value:0.##} стотинки.");

        var result = await _buyIn.BuyInAsync(
            table, playerId, chips, name, avatarUrl, offsetX, offsetY, zoom,
            Context.User.IsBot(), "join-table", Context.ConnectionAborted);
        ThrowIfBuyInFailed(result);

        // Table now has a player — clear its empty timestamp
        _tables.MarkEmpty(parsed, null);

        // Cancel any pending disconnect timer for this player (reconnect-to-same-table case)
        _gracePeriod.CancelGracePeriod(playerId);

        await Groups.AddToGroupAsync(Context.ConnectionId, tableId);
        await _broadcaster.BroadcastStateAsync(table);
        await BroadcastPublicTablesUpdated();
    }

    /// <summary>
    /// Maps an unsuccessful <see cref="BuyInResult"/> to the Bulgarian HubException a client
    /// should see. No-ops on success. <paramref name="alreadyAtAnotherTableMessage"/> lets
    /// admin-acting-for-another-player call sites (e.g. ApproveKibikJoin) use third-person
    /// phrasing instead of the default second-person one.
    /// </summary>
    private static void ThrowIfBuyInFailed(
        BuyInResult result, string alreadyAtAnotherTableMessage = "Вече си на друга маса.")
    {
        switch (result.Outcome)
        {
            case BuyInOutcome.Success:
                return;
            case BuyInOutcome.AlreadyAtAnotherTable:
                throw new HubException(alreadyAtAnotherTableMessage);
            case BuyInOutcome.InsufficientBalance:
                throw new HubException("Нямаш достатъчно стотинки.");
            case BuyInOutcome.ChipsServiceUnavailable:
                throw new HubException("Временна грешка. Опитай отново.");
            case BuyInOutcome.DomainRejected:
                throw new HubException(result.DomainErrorMessage);
            default:
                throw new HubException("Временна грешка. Опитай отново.");
        }
    }

    /// <summary>
    /// Reconnects a player whose WebSocket dropped but whose seat is still alive within the grace period.
    /// Cancels the pending disconnect timer, restores the connection mapping, and redelivers the player's
    /// hand if a round is in progress.
    /// </summary>
    public async Task RejoinTable(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        var seat     = table.FindSeat(playerId)
            ?? throw new HubException("Не си на тази маса.");

        await PerformRejoinAsync(table, seat);
    }

    private async Task PerformRejoinAsync(Table table, Seat seat)
    {
        // OnDisconnectedAsync clears the Redis one-table-at-a-time lock as soon as the socket
        // drops (so the player CAN rejoin before the grace period expires) — but that also means
        // nothing holds this table's slot for them in the meantime. Re-acquire it here before
        // touching the grace period: if it fails, the player already committed to a different
        // table from another connection during the outage, so this reconnect must be rejected
        // and the original seat's grace-period countdown must keep running untouched.
        if (!await _sessions.TryJoinTableAsync(seat.PlayerId, table.Id))
            throw new HubException("Вече си на друга маса.");

        var tableId = table.Id.Value.ToString();

        _gracePeriod.CancelGracePeriod(seat.PlayerId);
        _tables.RegisterConnection(Context.ConnectionId, seat.PlayerId);
        table.MarkReconnected(seat.PlayerId);

        await Groups.AddToGroupAsync(Context.ConnectionId, tableId);
        await _broadcaster.BroadcastStateAsync(table);

        var round = table.CurrentRound;
        if (round is not null && round.Phase != RoundPhase.Complete && seat.Hand is not null)
            await Clients.Caller.SendAsync("HandDealt", seat.Hand.Select(CardDto.From).ToList());
    }

    /// <summary>Sends the current table state to the caller only. Used on page load to restore state.</summary>
    public async Task RequestTableState(string tableId)
    {
        var table   = GetTable(tableId);
        var history = _tables.GetRoundHistory(table.Id);
        var state   = TableStateDto.From(table, history);
        await Clients.Caller.SendAsync("TableUpdated", state);
        if (table.FindSeat(GetPlayerId()) is not null)
            await SendPendingStartVoteToCallerAsync(table);
        // Self-healing: re-arms the turn-action backstop if a service restart wiped it,
        // or if it was somehow lost — cheap no-op otherwise (Sync only acts on change).
        _turnTimeout.Sync(table);
    }

    /// <summary>Allows the table creator to change rules between rounds.</summary>
    public async Task UpdateTableSettings(string tableId, CreateTableRequest request)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);

        TableRules newRules;
        try
        {
            newRules = TableRules.Create(
                request.ThreeSevensVariant,
                request.TwoSevensEnabled,
                request.MaxBlindCircles,
                request.AnteAmount,
                request.MaxPlayers,
                request.MaxBuyIn,
                request.CardRevealPolicy,
                request.AllowKibik);
        }
        catch (ArgumentException ex)
        {
            throw new HubException(ex.Message);
        }

        try
        {
            table.UpdateRules(playerId, newRules);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task LeaveTable(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        var parsed   = ParseTableId(tableId);

        // Already gone (a second click on "Напусни", or removed after the disconnect grace period):
        // leaving is done. Only drop the table's group — the player's one-table lock may already
        // belong to another table and must not be released here.
        if (table.FindSeat(playerId) is not { } seat)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, tableId);
            return;
        }

        var finalChips = seat.Chips;

        // Capture pot BEFORE Leave() — Table.Leave nullifies CurrentRound when the last seat is removed.
        var preLeaveRound  = table.CurrentRound;
        var potBeforeLeave = preLeaveRound is { Phase: not RoundPhase.Complete }
                             ? preLeaveRound.Pot.Total
                             : 0m;

        table.Leave(playerId);
        _seatSessions.SeatEnded(table, seat, SeatEndReason.Left);
        await _sessions.LeaveTableAsync(playerId);

        var round = table.CurrentRound;
        if (round is { IsReadyToComplete: true })
        {
            await CompleteRoundAsync(table, round, parsed);
        }
        else
        {
            var remaining = table.Seats.ToList();

            if (potBeforeLeave > 0)
            {
                if (remaining.Count == 0)
                {
                    // Last player leaving — return the stranded pot to them.
                    finalChips += potBeforeLeave;
                }
                else if (remaining.Count == 1 && round is { Phase: not RoundPhase.Complete })
                {
                    // One player remains but AutoWinnerId was null (e.g. BlindBet phase).
                    // Abandon atomically so the remaining player's own later leave does not double-credit.
                    var abandoned = table.AbandonCurrentRound();
                    await _settlement.PayOutAbandonedPotAsync(table, remaining[0].PlayerId, abandoned);
                }
            }

            if (table.Seats.Count == 0)
                _tables.MarkEmpty(parsed, DateTime.UtcNow);
            await _broadcaster.BroadcastStateAsync(table);
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, tableId);

        await _settlement.PayOutAsync(playerId, table.Id, finalChips, CancellationToken.None);

        await BroadcastPublicTablesUpdated();
        await _startVotes.PlayerLeftAsync(table, playerId);
    }

    public Task KickPlayer(string tableId, string targetPlayerId)
        => RemovePlayerFromTableAsync(tableId, targetPlayerId, permanent: false);

    public Task BanPlayer(string tableId, string targetPlayerId)
        => RemovePlayerFromTableAsync(tableId, targetPlayerId, permanent: true);

    private async Task RemovePlayerFromTableAsync(string tableId, string targetPlayerId, bool permanent)
    {
        var requesterId = GetPlayerId();
        var table       = GetTable(tableId);
        var parsed      = ParseTableId(tableId);

        if (!Guid.TryParse(targetPlayerId, out var targetGuid))
            throw new HubException("Невалидно ID на играч.");
        var targetId = new PlayerId(targetGuid);

        var targetSeat     = table.FindSeat(targetId);
        var finalChips     = targetSeat?.Chips ?? 0m;
        var preLeaveRound  = table.CurrentRound;
        var potBeforeLeave = preLeaveRound is { Phase: not RoundPhase.Complete }
                             ? preLeaveRound.Pot.Total
                             : 0m;

        try
        {
            if (permanent) table.Ban(requesterId, targetId);
            else           table.Kick(requesterId, targetId);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        if (targetSeat is not null)
            _seatSessions.SeatEnded(table, targetSeat, permanent ? SeatEndReason.Banned : SeatEndReason.Kicked);
        await _sessions.LeaveTableAsync(targetId);

        // Remove from group and notify the kicked/banned player BEFORE broadcasting
        // the updated table state — prevents them seeing the "join" panel for a moment.
        var targetConnectionId = _tables.GetConnectionForPlayer(targetId);
        if (targetConnectionId is not null)
        {
            var eventName = permanent ? "PlayerBanned" : "PlayerKicked";
            await Clients.Client(targetConnectionId).SendAsync(eventName, tableId);
            await Groups.RemoveFromGroupAsync(targetConnectionId, tableId);
        }

        var round = table.CurrentRound;
        if (round is { IsReadyToComplete: true })
        {
            await CompleteRoundAsync(table, round, parsed);
        }
        else
        {
            var remaining = table.Seats.ToList();
            if (potBeforeLeave > 0)
            {
                if (remaining.Count == 0)
                    finalChips += potBeforeLeave;
                else if (remaining.Count == 1 && round is { Phase: not RoundPhase.Complete })
                {
                    var abandoned = table.AbandonCurrentRound();
                    await _settlement.PayOutAbandonedPotAsync(table, remaining[0].PlayerId, abandoned);
                }
            }

            if (table.Seats.Count == 0)
                _tables.MarkEmpty(parsed, DateTime.UtcNow);
            else
                await _broadcaster.BroadcastStateAsync(table);
        }

        await _settlement.PayOutAsync(targetId, table.Id, finalChips, CancellationToken.None);
        await _startVotes.PlayerLeftAsync(table, targetId);
    }

    public async Task DeleteTable(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);

        if (table.IsHouseTable)
            throw new HubException("Официалните маси не могат да се закриват.");
        if (table.AdminId != playerId)
            throw new HubException("Само администраторът на масата може да я закрие.");

        // Snapshot remaining chips before any mutation.
        // seat.Chips = buy-in minus bets already placed in the pot, so this
        // correctly returns only the chips that never entered the pot.
        var refunds = table.Seats
            .Select(s => (s.PlayerId, s.Chips))
            .ToList();

        foreach (var seat in table.Seats)
            await _sessions.LeaveTableAsync(seat.PlayerId);

        _tables.DeleteTable(ParseTableId(tableId));
        _svarkaTimeout.Cancel(table.Id);
        await Clients.Group(GroupName(table.Id)).SendAsync("TableDeleted", tableId);
        await BroadcastPublicTablesUpdated();

        foreach (var (pid, chips) in refunds)
            await _settlement.PayOutAsync(pid, table.Id, chips, CancellationToken.None);
    }

    public async Task StartRound(string tableId)
    {
        var table    = GetTable(tableId);
        var playerId = GetPlayerId();
        _ = GetSeat(table, playerId);

        try
        {
            await _roundStarter.StartAsync(table);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }
    }

    /// <summary>
    /// Sends a start-round request to the table's "askable" players — seated, connected,
    /// and funded (0-chip players are never asked and can never block a round; a
    /// disconnected seat auto-participates instead, same as before). Askable players
    /// have <see cref="GameLimits.StartVoteTimeoutSeconds"/> seconds to respond; anyone
    /// who says no, or never responds, simply sits out this round and is asked again
    /// next time — the round starts as long as at least 2 funded players said yes.
    /// While a vote is already open, the caller is shown that vote instead.
    /// </summary>
    public async Task RequestStartRound(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        var parsed   = ParseTableId(tableId);
        _ = GetSeat(table, playerId);

        if (table.Seats.Count < 2)
            throw new HubException("Нужни са поне 2 играча.");

        var round = table.CurrentRound;
        if (round is not null && round.Phase is not RoundPhase.Complete)
            throw new HubException("Кръг вече е в ход.");

        var askable = table.Seats
            .Where(s => s.Status is not SeatStatus.Out and not SeatStatus.Disconnected && s.Chips > 0)
            .Select(s => s.PlayerId)
            .ToList();

        if (!_tables.TryRequestStart(parsed, playerId, GetDisplayName(), askable))
        {
            // A client that lost the open vote (the page was left and reopened) shows it again.
            await SendPendingStartVoteToCallerAsync(table);
            return;
        }

        var snapshot = _tables.GetStartVoteSnapshot(parsed);
        if (snapshot is null) return; // closed concurrently — nothing left to announce

        _startVotes.ArmTimeout(parsed, snapshot.VoteId);
        await Clients.Group(GroupName(table.Id)).SendAsync("StartRoundRequested", StartVoteMessages.Requested(GroupName(table.Id), snapshot), Context.ConnectionAborted);
        await Clients.Group(GroupName(table.Id)).SendAsync("StartVoteUpdated", StartVoteMessages.Updated(GroupName(table.Id), snapshot), Context.ConnectionAborted);
    }

    /// <summary>
    /// Records an explicit yes/no vote for the pending start-round request. Once every
    /// askable player has responded the round is finalized immediately; otherwise it
    /// finalizes when its time is up (see <see cref="IStartVoteService"/>).
    /// </summary>
    public async Task VoteStartRound(string tableId, bool accept)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        var parsed   = ParseTableId(tableId);
        _ = GetSeat(table, playerId);

        if (!_tables.RecordStartVote(parsed, playerId, accept))
            return; // no pending vote, or this player isn't askable — ignore

        var snapshot = _tables.GetStartVoteSnapshot(parsed);
        if (snapshot is null) return; // resolved concurrently — nothing left to do

        await Clients.Group(GroupName(table.Id)).SendAsync("StartVoteUpdated", StartVoteMessages.Updated(GroupName(table.Id), snapshot), Context.ConnectionAborted);

        if (snapshot.AllResponded)
            await _startVotes.FinalizeAsync(table, snapshot.VoteId);
    }

    /// <summary>
    /// Called by a client once its local countdown reaches zero. Any connected client can
    /// call this — it's a no-op unless a vote is genuinely still pending and its timeout
    /// has actually elapsed, so a stray or duplicate call from multiple clients is harmless.
    /// The server closes the vote on its own as well; this only spares the wait for it.
    /// </summary>
    public async Task FinalizeStartRound(string tableId)
    {
        var table  = GetTable(tableId);
        var parsed = ParseTableId(tableId);
        _ = GetSeat(table, GetPlayerId());

        var snapshot = _tables.GetStartVoteSnapshot(parsed);
        if (snapshot is null || snapshot.RemainingSeconds > 0) return;

        await _startVotes.FinalizeAsync(table, snapshot.VoteId);
    }

    /// <summary>Shows the caller the table's open start-round vote, if there is one.</summary>
    private async Task SendPendingStartVoteToCallerAsync(Table table)
    {
        if (_tables.GetStartVoteSnapshot(table.Id) is not { } snapshot) return;

        await Clients.Caller.SendAsync("StartRoundRequested", StartVoteMessages.Requested(GroupName(table.Id), snapshot), Context.ConnectionAborted);
        await Clients.Caller.SendAsync("StartVoteUpdated", StartVoteMessages.Updated(GroupName(table.Id), snapshot), Context.ConnectionAborted);
    }

    public async Task PlaceBlindBet(string tableId, decimal amount)
    {
        var table  = GetTable(tableId);
        var seat   = GetSeat(table, GetPlayerId());
        var parsed = ParseTableId(tableId);
        // BUG-04: guard null CurrentRound
        var round  = table.CurrentRound ?? throw new HubException("Няма активен рунд на тази маса.");

        try
        {
            round.PlaceBlindBet(seat, amount);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        // If this blind bet left the bettor at 0 chips, TryHandleAutoSvetloAsync voids the whole
        // blind sub-round (refunds everyone) and forces Svetlo — see Round.TryAutoSvetloFromBlind.
        if (await _svetlo.TryHandleAutoSvetloAsync(table, round, parsed, Context.ConnectionAborted)) return;

        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task EndBlindBetting(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        _ = GetSeat(table, playerId);
        var parsed   = ParseTableId(tableId);
        // BUG-04
        var round = table.CurrentRound ?? throw new HubException("Няма активен рунд на тази маса.");

        try
        {
            round.EndBlindBetting(playerId);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        // BUG-2/6: NormalBet may start with a 0-chip player — auto-Svetlo if so
        if (await _svetlo.TryHandleAutoSvetloAsync(table, round, parsed, Context.ConnectionAborted)) return;

        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task PlaceBet(string tableId, string action, decimal amount)
    {
        var table = GetTable(tableId);
        var seat  = GetSeat(table, GetPlayerId());
        if (!Enum.TryParse<BetAction>(action, ignoreCase: true, out var betAction)
            || !Enum.IsDefined(betAction))
            throw new HubException($"Невалидно действие: '{action}'.");

        // BUG-04
        var round = table.CurrentRound ?? throw new HubException("Няма активен рунд на тази маса.");

        try
        {
            round.PlaceBet(seat, betAction, amount);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }
        catch (ArgumentException ex)
        {
            throw new HubException(ex.Message);
        }

        var parsedId = ParseTableId(tableId);

        // GAME-07: auto-win when every other player has folded; also auto-showdown when all bets are matched
        if (round.IsReadyToComplete)
            await CompleteRoundAsync(table, round, parsedId);
        // BUG-6: call/raise may zero a player's chips — check auto-Svetlo before normal broadcast
        else if (await _svetlo.TryHandleAutoSvetloAsync(table, round, parsedId, Context.ConnectionAborted)) { /* handled */ }
        else
            await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task DeclareLightBet(string tableId)
    {
        var table  = GetTable(tableId);
        var seat   = GetSeat(table, GetPlayerId());
        var parsed = ParseTableId(tableId);
        var round  = table.CurrentRound ?? throw new HubException("Няма активен рунд на тази маса.");

        try { round.DeclareLightBet(seat); }
        catch (InvalidOperationException ex) { throw new HubException(ex.Message); }

        // Broadcast LightBet state BEFORE resolving so clients see revealed cards.
        await _broadcaster.BroadcastStateAsync(table);

        SvetloOutcome outcome;
        try { outcome = round.ResolveSvetloOutcome(seat.PlayerId, table.Rules); }
        catch (InvalidOperationException ex) { throw new HubException(ex.Message); }

        await _svetlo.HandleSvetloOutcomeAsync(table, round, parsed, seat.PlayerId, outcome, Context.ConnectionAborted);
    }

    public async Task CallShowdown(string tableId)
    {
        var table = GetTable(tableId);
        _ = GetSeat(table, GetPlayerId());
        // BUG-04
        var round = table.CurrentRound ?? throw new HubException("Няма активен рунд на тази маса.");
        await CompleteRoundAsync(table, round, ParseTableId(tableId));
    }

    /// <summary>
    /// Registers a non-tied player's decision to join the active svarka.
    /// Must be called before the tied player calls ContinueSvarka.
    /// </summary>
    public async Task RegisterSvarkaJoin(string tableId, bool wantsToJoin)
    {
        var playerId  = GetPlayerId();
        var table     = GetTable(tableId);
        var svarkaId  = ParseTableId(tableId);
        var winnerIds = _tables.GetSvarkaWinners(svarkaId);
        // Distinguishing "no svarka at all" from "it already continued" gives the player a
        // real reason instead of their click silently doing nothing (e.g. a fast tied player
        // hit ContinueSvarka right as this call was in flight).
        if (winnerIds is null)
            throw new HubException("Няма активна сварка на тази маса.");
        if (winnerIds.Count == 0)
            throw new HubException("Сварката вече продължи — не се прие включване.");

        var tiedPlayers = winnerIds.Select(id => new PlayerId(Guid.Parse(id))).ToList();
        if (tiedPlayers.Contains(playerId)) return; // tied players are already in

        _ = table.FindSeat(playerId) ?? throw new HubException("Не си на тази маса.");

        if (wantsToJoin)
            _tables.RegisterSvarkaJoin(svarkaId, playerId);

        await _broadcaster.BroadcastStateAsync(table, svarkaWinnerIds: winnerIds);
    }

    public async Task ContinueSvarka(string tableId, string[] joiningPlayerIds)
    {
        joiningPlayerIds ??= [];

        var playerId  = GetPlayerId();
        var table     = GetTable(tableId);
        _ = GetSeat(table, playerId);
        var svarkaId  = ParseTableId(tableId);
        var winnerIds = _tables.GetSvarkaWinners(svarkaId)
                        ?? throw new HubException("Няма активна сварка на тази маса.");

        var tiedPlayers = winnerIds.Select(id => new PlayerId(Guid.Parse(id))).ToList();

        // SEC-04: only a tied player can initiate the Svarka continuation
        if (!tiedPlayers.Contains(playerId))
            throw new HubException("Само наравен играч може да стартира продължението на сварката.");

        var round = table.CurrentRound
            ?? throw new HubException("Няма активен рунд на тази маса.");
        var explicitJoiners = joiningPlayerIds
            .Select(raw => Guid.TryParse(raw, out var g) ? (PlayerId?)new PlayerId(g) : null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToList();

        bool continued;
        try
        {
            // Not the caller's token: the continuation moves chips (joiners' entry fees) and must
            // run to the end even if this connection drops mid-call.
            continued = await _svarkaContinuation.ContinueAsync(table, round, explicitJoiners, CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }
        if (!continued)
            throw new HubException("Сварката вече продължи.");
    }

    public async Task RefreshMyAvatar(string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        var playerId = GetPlayerId();
        var table    = _tables.FindTableForPlayer(playerId);
        if (table is null) return;

        table.UpdateSeatAvatar(playerId, avatarUrl, offsetX, offsetY, zoom);
        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task ChooseRevealCards(string tableId, bool reveal)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);
        var seat     = GetSeat(table, playerId);
        var round    = table.CurrentRound;

        if (round is null || round.Phase is not (RoundPhase.Complete or RoundPhase.Svarka))
            throw new HubException("Разкриването на карти е позволено само след края на рунда.");

        if (reveal && !seat.CardsRevealed)
        {
            seat.RevealCards();
            await _broadcaster.BroadcastStateAsync(table);
        }
        else if (!reveal)
        {
            seat.DeclineReveal();
            await Clients.Caller.SendAsync("RevealChoiceAcknowledged");
        }

        // If every active player has already decided, cancel the background task early
        // instead of waiting for the full 10-second timeout.
        var allDecided = table.Seats
            .Where(s => s.IsActive && s.Hand is not null)
            .All(s => s.CardsRevealed || s.RevealDeclined);
        if (allDecided)
            _tables.CancelRevealToken(table.Id);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Кибик (observer) hub methods
    // ─────────────────────────────────────────────────────────────────────────

    public Task WatchTable(string tableId)
        => WatchTableCore(tableId, password: null);

    public Task WatchTableWithPassword(string tableId, string password)
        => WatchTableCore(tableId, password);

    private async Task WatchTableCore(string tableId, string? password)
    {
        var playerId    = GetPlayerId();
        var displayName = GetDisplayName();
        var avatarUrl   = Context.User?.FindFirst("avatar")?.Value;
        var table       = GetTable(tableId);

        if (!table.AllowKibik)
            throw new HubException("Тази маса не позволява кибици.");

        if (table.IsBanned(playerId))
            throw new HubException("Забранен си от тази маса.");

        // Already seated as a player — no need to watch
        if (table.FindSeat(playerId) is not null)
            throw new HubException("Вече си на тази маса като играч.");

        // Password check for private tables
        if (table.Password is not null && !string.Equals(table.Password, password, StringComparison.Ordinal))
            throw new HubException("Грешна парола за маса.");

        // If already observing (e.g. reconnect), just add to group and send state
        if (table.IsObserver(playerId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, tableId);
            var history = _tables.GetRoundHistory(table.Id);
            await Clients.Caller.SendAsync("TableUpdated", TableStateDto.From(table, history));
            return;
        }

        TableObserver observer;
        try
        {
            observer = table.AddObserver(playerId, displayName, avatarUrl);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, tableId);

        if (observer.IsApproved)
        {
            // Public / house table — admitted immediately
            await _broadcaster.BroadcastStateAsync(table);
        }
        else
        {
            // Private table — notify admin and tell the kibik they are pending
            var adminConnectionId = _tables.GetConnectionForPlayer(table.AdminId);
            if (adminConnectionId is not null)
            {
                await Clients.Client(adminConnectionId).SendAsync(
                    "KibikRequested",
                    new { tableId, playerId = playerId.Value.ToString(), displayName });
            }

            await Clients.Caller.SendAsync("KibikPending", new { tableId });
        }
    }

    public async Task StopWatching(string tableId)
    {
        var playerId = GetPlayerId();
        var table    = GetTable(tableId);

        table.RemoveObserver(playerId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, tableId);
        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task ApproveKibik(string tableId, string observerPlayerId)
    {
        var adminId  = GetPlayerId();
        var table    = GetTable(tableId);

        if (!Guid.TryParse(observerPlayerId, out var observerGuid))
            throw new HubException("Невалидно ID на кибик.");
        var observerId = new PlayerId(observerGuid);

        TableObserver observer;
        try
        {
            observer = table.ApproveObserver(adminId, observerId);
        }
        catch (InvalidOperationException ex)
        {
            throw new HubException(ex.Message);
        }

        // Notify the approved kibik
        var observerConnectionId = _tables.GetConnectionForPlayer(observerId);
        if (observerConnectionId is not null)
            await Clients.Client(observerConnectionId).SendAsync("KibikApproved", new { tableId });

        await _broadcaster.BroadcastStateAsync(table);
    }

    public async Task DenyKibik(string tableId, string observerPlayerId)
    {
        var adminId = GetPlayerId();
        var table   = GetTable(tableId);

        if (adminId != table.AdminId)
            throw new HubException("Само администраторът може да отхвърля кибици.");

        if (!Guid.TryParse(observerPlayerId, out var observerGuid))
            throw new HubException("Невалидно ID на кибик.");
        var observerId = new PlayerId(observerGuid);

        table.RemoveObserver(observerId);

        var observerConnectionId = _tables.GetConnectionForPlayer(observerId);
        if (observerConnectionId is not null)
        {
            await Clients.Client(observerConnectionId).SendAsync("KibikDenied", new { tableId });
            await Groups.RemoveFromGroupAsync(observerConnectionId, tableId);
        }

        await _broadcaster.BroadcastStateAsync(table);
    }

    /// <summary>Кибик requests to join as a player.
    /// House/official tables: auto-approved (first-come, first-served).
    /// Private tables: admin must approve.</summary>
    public async Task RequestJoinAsPlayer(string tableId, decimal chips, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        var playerId    = GetPlayerId();
        var displayName = GetDisplayName();
        var table       = GetTable(tableId);

        if (!table.IsObserver(playerId))
            throw new HubException("Трябва да гледаш масата, за да поискаш да се присъединиш.");

        if (chips <= 0 || chips > GameLimits.MaxChipsPerBuyIn)
            throw new HubException("Стотинките трябва да са между 0.01 и 1 000 000.");

        // House (official) tables have no human admin — auto-approve on the spot.
        if (table.IsHouseTable)
        {
            await AutoJoinKibikAsync(tableId, table, playerId, displayName, chips, avatarUrl, offsetX, offsetY, zoom);
            return;
        }

        var adminConnectionId = _tables.GetConnectionForPlayer(table.AdminId);
        if (adminConnectionId is null)
            throw new HubException("Администраторът не е онлайн в момента. Опитай отново по-късно.");

        await Clients.Client(adminConnectionId).SendAsync(
            "KibikJoinRequested",
            new { tableId, playerId = playerId.Value.ToString(), displayName, avatarUrl, chips, offsetX, offsetY, zoom });

        await Clients.Caller.SendAsync("KibikJoinPending", new { tableId });
    }

    /// <summary>Runs the full JoinTable logic for a kibik without requiring admin approval.</summary>
    private async Task AutoJoinKibikAsync(string tableId, Table table, PlayerId playerId, string displayName,
        decimal chips, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        var parsed = ParseTableId(tableId);

        // Minimum buy-in (5× ante) is enforced by Table.Join itself — see below.
        if (table.Rules.MaxBuyIn.HasValue && chips > table.Rules.MaxBuyIn.Value)
            throw new HubException($"Максимум {table.Rules.MaxBuyIn.Value:0.##} стотинки.");

        var result = await _buyIn.BuyInAsync(
            table, playerId, chips, displayName, avatarUrl, offsetX, offsetY, zoom,
            isBot: false, "kibik-auto-join", Context.ConnectionAborted);
        ThrowIfBuyInFailed(result);

        // Only drop the observer entry once the buy-in actually succeeded — an insufficient-
        // balance/unavailable/domain-rejected outcome must leave the kibik still watching.
        table.RemoveObserver(playerId);
        _tables.MarkEmpty(parsed, null);

        await Clients.Caller.SendAsync("KibikJoinApproved", new { tableId });
        await _broadcaster.BroadcastStateAsync(table);
        await BroadcastPublicTablesUpdated();
    }

    /// <summary>Admin approves a Кибик's request to play — runs the full JoinTable logic.</summary>
    public async Task ApproveKibikJoin(string tableId, string observerPlayerId, decimal chips, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        var adminId = GetPlayerId();
        var table   = GetTable(tableId);
        var parsed  = ParseTableId(tableId);

        if (adminId != table.AdminId)
            throw new HubException("Само администраторът може да одобрява.");

        if (!Guid.TryParse(observerPlayerId, out var observerGuid))
            throw new HubException("Невалидно ID на кибик.");
        var observerId = new PlayerId(observerGuid);

        var observer = table.GetObserver(observerId)
            ?? throw new HubException("Играчът вече не гледа тази маса.");

        var observerConnectionId = _tables.GetConnectionForPlayer(observerId);

        // Minimum buy-in (5× ante) is enforced by Table.Join itself — see below.
        if (table.Rules.MaxBuyIn.HasValue && chips > table.Rules.MaxBuyIn.Value)
            throw new HubException($"Максимум {table.Rules.MaxBuyIn.Value:0.##} стотинки.");

        var result = await _buyIn.BuyInAsync(
            table, observerId, chips, observer.DisplayName, avatarUrl, offsetX, offsetY, zoom,
            isBot: false, "kibik-admin-approve", Context.ConnectionAborted);
        ThrowIfBuyInFailed(result, alreadyAtAnotherTableMessage: "Играчът вече е на друга маса.");

        // Only drop the observer entry once the buy-in actually succeeded — an insufficient-
        // balance/unavailable/domain-rejected outcome must leave the kibik still watching.
        table.RemoveObserver(observerId);
        _tables.MarkEmpty(parsed, null);

        // Notify the kibik they've been approved and can switch to player mode
        if (observerConnectionId is not null)
            await Clients.Client(observerConnectionId).SendAsync("KibikJoinApproved", new { tableId });

        await _broadcaster.BroadcastStateAsync(table);
        await BroadcastPublicTablesUpdated();
    }

    public async Task DenyKibikJoin(string tableId, string observerPlayerId)
    {
        var adminId = GetPlayerId();
        var table   = GetTable(tableId);

        if (adminId != table.AdminId)
            throw new HubException("Само администраторът може да отхвърля.");

        if (!Guid.TryParse(observerPlayerId, out var observerGuid))
            throw new HubException("Невалидно ID на кибик.");

        var observerId           = new PlayerId(observerGuid);
        var observerConnectionId = _tables.GetConnectionForPlayer(observerId);
        if (observerConnectionId is not null)
            await Clients.Client(observerConnectionId).SendAsync("KibikJoinDenied", new { tableId });
    }

    /// <summary>
    /// Runs the showdown, awards (or carries) the pot, publishes the integration event,
    /// and broadcasts updated state. Used by both CallShowdown and the auto-win path.
    /// </summary>
    private Task CompleteRoundAsync(Table table, Round round, TableId tableId)
        => _roundCompletion.CompleteRoundAsync(table, round, tableId, Context.ConnectionAborted);

    private PlayerId GetPlayerId()
    {
        var sub = Context.User.GetSubjectId()
            ?? throw new HubException("Неоторизиран достъп.");
        if (!Guid.TryParse(sub, out var guid))
            throw new HubException("Неоторизиран достъп.");
        return new PlayerId(guid);
    }

    private string GetDisplayName() => Context.User.GetDisplayName("Играч");

    private async Task BroadcastPublicTablesUpdated()
        => await Clients.Group("lobby").SendAsync("PublicTablesUpdated");

    // A missing table is an ordinary client situation, not a server error: table ids change on every
    // Game start, so every client reconnecting after a restart asks for its old one.
    private Table GetTable(string tableId)
        => _tables.FindTable(ParseTableId(tableId))
           ?? throw new HubException("Масата вече не съществува.");

    private static Domain.Entities.Seat GetSeat(Table table, PlayerId playerId)
        => table.Seats.FirstOrDefault(s => s.PlayerId == playerId)
           ?? throw new HubException("Не си на тази маса.");

    private static TableId ParseTableId(string tableId)
    {
        if (!Guid.TryParse(tableId, out var guid))
            throw new HubException($"Невалидно ID на маса: {tableId}");
        return new TableId(guid);
    }

    private static string GroupName(TableId tableId) => tableId.Value.ToString();
}

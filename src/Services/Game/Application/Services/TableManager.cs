using System.Collections.Concurrent;
using Svara.Game.Application.Dtos;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class TableManager : ITableManager
{
    private sealed class TableEntry(Table table)
    {
        public Table Table { get; } = table;

        // BUG-01: volatile reference — guarantees memory visibility across threads
        private IReadOnlyList<string>? _pendingSvarkaWinnerIds;
        public IReadOnlyList<string>? PendingSvarkaWinnerIds
        {
            get => Volatile.Read(ref _pendingSvarkaWinnerIds);
            set => Volatile.Write(ref _pendingSvarkaWinnerIds, value);
        }

        // Reference type — Volatile.Read/Write work directly, no boxing needed.
        private IReadOnlyList<PlayerId>? _pendingSvetloPlayerIds;
        public IReadOnlyList<PlayerId>? PendingSvetloPlayerIds
        {
            get => Volatile.Read(ref _pendingSvetloPlayerIds);
            set => Volatile.Write(ref _pendingSvetloPlayerIds, value);
        }

        // BUG-01 / BUG-15: Interlocked for atomic increment and atomic read-and-reset
        private int _svarkaChainLength;
        public void IncrementSvarkaChainLength() =>
            Interlocked.Increment(ref _svarkaChainLength);
        public int GetAndResetSvarkaChainLength() =>
            Interlocked.Exchange(ref _svarkaChainLength, 0);

        // Tracks when this table became empty for auto-cleanup purposes.
        private long _emptyAtTicks = 0; // 0 means "has players"
        public void SetEmptyAt(DateTime? when)
            => Interlocked.Exchange(ref _emptyAtTicks, when.HasValue ? when.Value.Ticks : 0L);
        public DateTime? EmptyAt
        {
            get { var t = Interlocked.Read(ref _emptyAtTicks); return t == 0 ? null : new DateTime(t, DateTimeKind.Utc); }
        }

        // ── Start-round vote ──────────────────────────────────────────────────
        // Only funded, connected seats (the "askable" set) are asked to decide — a
        // 0-chip player can never be asked and can never block a round. Any askable
        // player who explicitly says no, or never responds within the timeout, simply
        // sits out this round; the round starts with whoever said yes, as long as at
        // least 2 funded players did. See CLAUDE task: start-round vote redesign.
        private readonly object _voteLock = new();
        private HashSet<PlayerId>? _startAskable;
        private Dictionary<PlayerId, bool>? _startVotes;
        private DateTime _startVoteStartedAtUtc;
        private Guid _startVoteId;
        private PlayerId _startRequesterId;
        private string _startRequesterName = string.Empty;

        public bool TrySetStartVote(PlayerId requesterId, string requesterName, IReadOnlyCollection<PlayerId> askable)
        {
            lock (_voteLock)
            {
                // A pending vote older than 2x the timeout is stale (its server-side clock was
                // lost somehow) — clear it instead of permanently blocking new requests.
                if (_startVotes is not null &&
                    DateTime.UtcNow - _startVoteStartedAtUtc < TimeSpan.FromSeconds(GameLimits.StartVoteTimeoutSeconds * 2))
                    return false;

                _startAskable = [..askable];
                _startVotes   = new Dictionary<PlayerId, bool>();
                if (_startAskable.Contains(requesterId))
                    _startVotes[requesterId] = true; // requester implicitly votes yes
                _startVoteStartedAtUtc = DateTime.UtcNow;
                _startVoteId           = Guid.NewGuid();
                _startRequesterId      = requesterId;
                _startRequesterName    = requesterName;
                return true;
            }
        }

        /// <summary>Records an explicit vote. Returns false if there's no pending vote or the voter isn't askable.</summary>
        public bool RecordVote(PlayerId voterId, bool accept)
        {
            lock (_voteLock)
            {
                if (_startVotes is null || _startAskable is null || !_startAskable.Contains(voterId))
                    return false;
                _startVotes[voterId] = accept;
                return true;
            }
        }

        public StartVoteSnapshot? GetStartVoteSnapshot()
        {
            lock (_voteLock) return SnapshotLocked();
        }

        public StartVoteSnapshot? TakeStartVote(Guid voteId)
        {
            lock (_voteLock)
            {
                if (_startVotes is null || _startVoteId != voteId) return null;
                var snapshot = SnapshotLocked();
                _startVotes   = null;
                _startAskable = null;
                return snapshot;
            }
        }

        public StartVoteSnapshot? DropFromStartVote(PlayerId playerId)
        {
            lock (_voteLock)
            {
                if (_startAskable is null || !_startAskable.Remove(playerId)) return null;
                _startVotes?.Remove(playerId);
                return SnapshotLocked();
            }
        }

        private StartVoteSnapshot? SnapshotLocked()
        {
            if (_startVotes is null || _startAskable is null) return null;
            var elapsed   = DateTime.UtcNow - _startVoteStartedAtUtc;
            var remaining = Math.Max(0, GameLimits.StartVoteTimeoutSeconds - (int)elapsed.TotalSeconds);
            return new StartVoteSnapshot(
                _startVoteId,
                _startRequesterId,
                _startRequesterName,
                [.._startAskable],
                new Dictionary<PlayerId, bool>(_startVotes),
                remaining);
        }

        // ── Per-round reveal-choice cancellation ──────────────────────────────
        private readonly object _revealCtsLock = new();
        private CancellationTokenSource? _revealCts;

        public CancellationToken GetOrCreateRevealToken()
        {
            lock (_revealCtsLock)
            {
                _revealCts?.Cancel();
                _revealCts?.Dispose();
                _revealCts = new CancellationTokenSource();
                return _revealCts.Token;
            }
        }

        public void CancelRevealToken()
        {
            lock (_revealCtsLock)
            {
                _revealCts?.Cancel();
                _revealCts?.Dispose();
                _revealCts = null;
            }
        }

        // ── Turn-action timeout token (server-side backstop for blind/normal-bet decisions) ──
        private readonly object _turnCtsLock = new();
        private CancellationTokenSource? _turnCts;

        public CancellationToken GetOrCreateTurnToken()
        {
            lock (_turnCtsLock)
            {
                _turnCts?.Cancel();
                _turnCts?.Dispose();
                _turnCts = new CancellationTokenSource();
                return _turnCts.Token;
            }
        }

        public void CancelTurnToken()
        {
            lock (_turnCtsLock)
            {
                _turnCts?.Cancel();
                _turnCts?.Dispose();
                _turnCts = null;
            }
        }

        // ── Svarka join registrations ─────────────────────────────────────────
        private readonly object _svarkaJoinLock = new();
        private HashSet<PlayerId>? _svarkaJoiners;

        public void RegisterSvarkaJoin(PlayerId playerId)
        {
            lock (_svarkaJoinLock) { (_svarkaJoiners ??= []).Add(playerId); }
        }

        public IReadOnlyList<PlayerId> GetAndClearSvarkaJoiners()
        {
            lock (_svarkaJoinLock)
            {
                var result = _svarkaJoiners?.ToList() ?? [];
                _svarkaJoiners = null;
                return result;
            }
        }

        // ── Round history ring-buffer ──────────────────────────────────────────
        private readonly object _historyLock = new();
        private readonly List<RoundHistoryEntryDto> _history = new();
        private int _roundIndex;

        public IReadOnlyList<RoundHistoryEntryDto> History
        {
            get { lock (_historyLock) return _history.ToList(); }
        }

        public void AddHistoryEntry(string winnerName, string combination, decimal pot, double score)
        {
            lock (_historyLock)
            {
                _roundIndex++;
                _history.Insert(0, new RoundHistoryEntryDto(_roundIndex, winnerName, combination, pot, score));
                if (_history.Count > 10)
                    _history.RemoveAt(_history.Count - 1);
            }
        }
    }

    // Fixed identity used for all house-created tables.
    private static readonly PlayerId HousePlayerId = new(new Guid("00000000-0000-0000-0000-000000000001"));

    private readonly ConcurrentDictionary<TableId, TableEntry>  _tables             = new();
    private readonly ConcurrentDictionary<string,  PlayerId>    _connectionToPlayer = new();
    private readonly ConcurrentDictionary<PlayerId, string>     _playerToConnection = new();
    private readonly IShowdownService                           _showdownService;

    public TableManager(IShowdownService showdownService)
        => _showdownService = showdownService;

    public void RegisterConnection(string connectionId, PlayerId playerId)
    {
        _connectionToPlayer[connectionId] = playerId;
        _playerToConnection[playerId]     = connectionId;
    }

    public string? GetConnectionForPlayer(PlayerId playerId)
        => _playerToConnection.TryGetValue(playerId, out var conn) ? conn : null;

    public void RemoveConnection(string connectionId)
    {
        if (!_connectionToPlayer.TryRemove(connectionId, out var playerId))
            return;

        // BUG-1: only clear the reverse mapping if it still points to THIS connection.
        // After a fast reconnect the player already maps to a newer connection id, and a
        // late OnDisconnected for the old socket must not delete the live mapping.
        ((ICollection<KeyValuePair<PlayerId, string>>)_playerToConnection)
            .Remove(new KeyValuePair<PlayerId, string>(playerId, connectionId));
    }

    public void AssertCanCreateTable(PlayerId creatorId)
    {
        var count = _tables.Values.Count(e => e.Table.CreatorId == creatorId && !e.Table.IsHouseTable);
        if (count >= GameLimits.MaxOpenTablesPerPlayer)
            throw new InvalidOperationException(
                $"Можеш да имаш максимум {GameLimits.MaxOpenTablesPerPlayer} отворени маси едновременно.");
    }

    public Table CreateTable(TableRules rules, PlayerId creatorId, string creatorName, string name, string? password = null)
    {
        var table = new Table(rules, _showdownService, creatorId, creatorName, password: password, name: name);
        _tables[table.Id] = new TableEntry(table);
        return table;
    }

    public Table CreateHouseTable(TableRules rules, string name)
    {
        var table = new Table(rules, _showdownService, HousePlayerId, "Свара.bg", password: null, isHouseTable: true, name: name);
        _tables[table.Id] = new TableEntry(table);
        return table;
    }

    public Table GetTable(TableId tableId)
    {
        if (!_tables.TryGetValue(tableId, out var entry))
            throw new InvalidOperationException($"Table {tableId} not found.");
        return entry.Table;
    }

    public Table? FindTable(TableId tableId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.Table : null;

    public IReadOnlyList<Table> GetAllTables()
        => _tables.Values.Select(e => e.Table).ToList();

    public Table? FindTableForPlayer(PlayerId playerId)
        => _tables.Values
            .Select(e => e.Table)
            .FirstOrDefault(t => t.Seats.Any(s => s.PlayerId == playerId));

    public void DeleteTable(TableId tableId)
    {
        if (_tables.TryRemove(tableId, out var entry))
        {
            entry.CancelRevealToken();
            entry.CancelTurnToken();
        }
    }

    public void MarkEmpty(TableId tableId, DateTime? emptyAt)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.SetEmptyAt(emptyAt);
    }

    public IReadOnlyList<Table> GetTablesEmptyFor(TimeSpan duration)
    {
        var cutoff = DateTime.UtcNow - duration;
        return _tables.Values
            .Where(e => !e.Table.IsHouseTable && e.EmptyAt.HasValue && e.EmptyAt.Value <= cutoff)
            .Select(e => e.Table)
            .ToList();
    }

    public void StoreSvarkaWinners(TableId tableId, IReadOnlyList<string> winnerIds)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.PendingSvarkaWinnerIds = winnerIds;
    }

    public IReadOnlyList<string>? GetSvarkaWinners(TableId tableId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.PendingSvarkaWinnerIds : null;

    public void RegisterSvarkaJoin(TableId tableId, PlayerId playerId)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.RegisterSvarkaJoin(playerId);
    }

    public IReadOnlyList<PlayerId> GetAndClearSvarkaJoiners(TableId tableId)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return [];
        return entry.GetAndClearSvarkaJoiners();
    }

    public void StoreSvetloPlayerIds(TableId tableId, IReadOnlyList<PlayerId>? playerIds)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.PendingSvetloPlayerIds = playerIds;
    }

    public IReadOnlyList<PlayerId>? GetSvetloPlayerIds(TableId tableId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.PendingSvetloPlayerIds : null;

    public void IncrementSvarkaCount(TableId tableId)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.IncrementSvarkaChainLength();
    }

    public int GetAndResetSvarkaCount(TableId tableId)
    {
        if (!_tables.TryGetValue(tableId, out var entry))
            return 0;
        return entry.GetAndResetSvarkaChainLength();
    }

    public CancellationToken GetOrCreateRevealToken(TableId tableId)
    {
        if (!_tables.TryGetValue(tableId, out var entry))
            return CancellationToken.None;
        return entry.GetOrCreateRevealToken();
    }

    public void CancelRevealToken(TableId tableId)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.CancelRevealToken();
    }

    public CancellationToken GetOrCreateTurnToken(TableId tableId)
    {
        if (!_tables.TryGetValue(tableId, out var entry))
            return CancellationToken.None;
        return entry.GetOrCreateTurnToken();
    }

    public void CancelTurnToken(TableId tableId)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.CancelTurnToken();
    }

    public void AddRoundHistory(TableId tableId, string winnerName, string combination, decimal pot, double score)
    {
        if (_tables.TryGetValue(tableId, out var entry))
            entry.AddHistoryEntry(winnerName, combination, pot, score);
    }

    public IReadOnlyList<RoundHistoryEntryDto> GetRoundHistory(TableId tableId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.History : [];

    public bool TryRequestStart(TableId tableId, PlayerId requesterId, string requesterName, IReadOnlyCollection<PlayerId> askable)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return false;
        return entry.TrySetStartVote(requesterId, requesterName, askable);
    }

    public bool RecordStartVote(TableId tableId, PlayerId voterId, bool accept)
    {
        if (!_tables.TryGetValue(tableId, out var entry)) return false;
        return entry.RecordVote(voterId, accept);
    }

    public StartVoteSnapshot? GetStartVoteSnapshot(TableId tableId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.GetStartVoteSnapshot() : null;

    public StartVoteSnapshot? TakeStartVote(TableId tableId, Guid voteId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.TakeStartVote(voteId) : null;

    public StartVoteSnapshot? DropFromStartVote(TableId tableId, PlayerId playerId)
        => _tables.TryGetValue(tableId, out var entry) ? entry.DropFromStartVote(playerId) : null;
}

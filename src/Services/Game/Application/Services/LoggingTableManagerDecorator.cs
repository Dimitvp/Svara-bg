using Microsoft.Extensions.Logging;
using Svara.Game.Application.Dtos;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

internal sealed class LoggingTableManagerDecorator : ITableManager
{
    private readonly ITableManager _inner;
    private readonly ILogger<LoggingTableManagerDecorator> _logger;

    public LoggingTableManagerDecorator(ITableManager inner, ILogger<LoggingTableManagerDecorator> logger)
    {
        _inner  = inner;
        _logger = logger;
    }

    public void AssertCanCreateTable(PlayerId creatorId)
        => _inner.AssertCanCreateTable(creatorId);

    public Domain.Aggregates.Table CreateTable(Shared.Domain.ValueObjects.TableRules rules, PlayerId creatorId, string creatorName, string name, string? password = null)
    {
        var table = _inner.CreateTable(rules, creatorId, creatorName, name, password);
        _logger.LogInformation("Table created: {TableId} Name={Name} Creator={CreatorId} Private={IsPrivate}",
            table.Id.Value, table.Name, creatorId.Value, password is not null);
        return table;
    }

    public Domain.Aggregates.Table CreateHouseTable(Shared.Domain.ValueObjects.TableRules rules, string name)
    {
        var table = _inner.CreateHouseTable(rules, name);
        _logger.LogInformation("House table created: {TableId} Name={Name}",
            table.Id.Value, table.Name);
        return table;
    }

    public Domain.Aggregates.Table GetTable(TableId tableId)
        => _inner.GetTable(tableId);

    public Domain.Aggregates.Table? FindTable(TableId tableId)
        => _inner.FindTable(tableId);

    public IReadOnlyList<Domain.Aggregates.Table> GetAllTables()
        => _inner.GetAllTables();

    public Domain.Aggregates.Table? FindTableForPlayer(PlayerId playerId)
        => _inner.FindTableForPlayer(playerId);

    public void DeleteTable(TableId tableId)
    {
        _inner.DeleteTable(tableId);
        _logger.LogInformation("Table {TableId} deleted", tableId.Value);
    }

    public void MarkEmpty(TableId tableId, DateTime? emptyAt)
        => _inner.MarkEmpty(tableId, emptyAt);

    public IReadOnlyList<Domain.Aggregates.Table> GetTablesEmptyFor(TimeSpan duration)
        => _inner.GetTablesEmptyFor(duration);

    public void RegisterConnection(string connectionId, PlayerId playerId)
    {
        _inner.RegisterConnection(connectionId, playerId);
        _logger.LogDebug("Connection {ConnectionId} registered", connectionId);
    }

    public string? GetConnectionForPlayer(PlayerId playerId)
        => _inner.GetConnectionForPlayer(playerId);

    public void RemoveConnection(string connectionId)
    {
        _inner.RemoveConnection(connectionId);
        _logger.LogDebug("Connection {ConnectionId} removed", connectionId);
    }

    public void StoreSvarkaWinners(TableId tableId, IReadOnlyList<string> winnerIds)
    {
        _inner.StoreSvarkaWinners(tableId, winnerIds);
        _logger.LogInformation("Svarka winners stored for table {TableId}: {WinnerCount} player(s)",
            tableId.Value, winnerIds.Count);
    }

    public IReadOnlyList<string>? GetSvarkaWinners(TableId tableId)
        => _inner.GetSvarkaWinners(tableId);

    public void RegisterSvarkaJoin(TableId tableId, Shared.Domain.ValueObjects.PlayerId playerId)
        => _inner.RegisterSvarkaJoin(tableId, playerId);

    public IReadOnlyList<Shared.Domain.ValueObjects.PlayerId> GetAndClearSvarkaJoiners(TableId tableId)
        => _inner.GetAndClearSvarkaJoiners(tableId);

    public void StoreSvetloPlayerIds(TableId tableId, IReadOnlyList<Shared.Domain.ValueObjects.PlayerId>? playerIds)
        => _inner.StoreSvetloPlayerIds(tableId, playerIds);

    public IReadOnlyList<Shared.Domain.ValueObjects.PlayerId>? GetSvetloPlayerIds(TableId tableId)
        => _inner.GetSvetloPlayerIds(tableId);

    public void IncrementSvarkaCount(TableId tableId)
    {
        _inner.IncrementSvarkaCount(tableId);
        _logger.LogInformation("Svarka chain incremented for table {TableId}", tableId.Value);
    }

    public int GetAndResetSvarkaCount(TableId tableId)
    {
        var count = _inner.GetAndResetSvarkaCount(tableId);
        _logger.LogInformation("Svarka chain length {SvarkaCount} reset for table {TableId}",
            count, tableId.Value);
        return count;
    }

    public bool TryRequestStart(TableId tableId, Shared.Domain.ValueObjects.PlayerId requesterId, string requesterName, IReadOnlyCollection<Shared.Domain.ValueObjects.PlayerId> askable)
        => _inner.TryRequestStart(tableId, requesterId, requesterName, askable);

    public bool RecordStartVote(TableId tableId, Shared.Domain.ValueObjects.PlayerId voterId, bool accept)
        => _inner.RecordStartVote(tableId, voterId, accept);

    public StartVoteSnapshot? GetStartVoteSnapshot(TableId tableId)
        => _inner.GetStartVoteSnapshot(tableId);

    public StartVoteSnapshot? TakeStartVote(TableId tableId, Guid voteId)
        => _inner.TakeStartVote(tableId, voteId);

    public StartVoteSnapshot? DropFromStartVote(TableId tableId, Shared.Domain.ValueObjects.PlayerId playerId)
        => _inner.DropFromStartVote(tableId, playerId);

    public CancellationToken GetOrCreateRevealToken(TableId tableId)
        => _inner.GetOrCreateRevealToken(tableId);

    public void CancelRevealToken(TableId tableId)
        => _inner.CancelRevealToken(tableId);

    public CancellationToken GetOrCreateTurnToken(TableId tableId)
        => _inner.GetOrCreateTurnToken(tableId);

    public void CancelTurnToken(TableId tableId)
        => _inner.CancelTurnToken(tableId);

    public void AddRoundHistory(TableId tableId, string winnerName, string combination, decimal pot, double score)
        => _inner.AddRoundHistory(tableId, winnerName, combination, pot, score);

    public IReadOnlyList<RoundHistoryEntryDto> GetRoundHistory(TableId tableId)
        => _inner.GetRoundHistory(tableId);
}

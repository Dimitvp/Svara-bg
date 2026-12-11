using Svara.Game.Application.Dtos;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface ITableManager
{
    /// Maps an authenticated connection to its known PlayerId (from JWT sub claim).
    void RegisterConnection(string connectionId, PlayerId playerId);

    string? GetConnectionForPlayer(PlayerId playerId);
    void RemoveConnection(string connectionId);

    /// <summary>Throws <see cref="InvalidOperationException"/> if the player already owns 3 or more open tables.</summary>
    void AssertCanCreateTable(PlayerId creatorId);
    Table CreateTable(TableRules rules, PlayerId creatorId, string creatorName, string name, string? password = null);
    Table CreateHouseTable(TableRules rules, string name);
    Table GetTable(TableId tableId);
    IReadOnlyList<Table> GetAllTables();
    /// <summary>Returns the table with the given ID, or null if it does not exist.</summary>
    Table? FindTable(TableId tableId);
    /// <summary>Returns the table the player is currently seated at, or null.</summary>
    Table? FindTableForPlayer(PlayerId playerId);
    void DeleteTable(TableId tableId);

    /// <summary>Records when a table became empty (pass null to clear — table has players again).</summary>
    void MarkEmpty(TableId tableId, DateTime? emptyAt);
    /// <summary>Returns non-house tables that have been empty for at least <paramref name="duration"/>.</summary>
    IReadOnlyList<Table> GetTablesEmptyFor(TimeSpan duration);

    void StoreSvarkaWinners(TableId tableId, IReadOnlyList<string> winnerIds);
    IReadOnlyList<string>? GetSvarkaWinners(TableId tableId);

    /// <summary>
    /// Registers that a non-tied player wants to join the current svarka.
    /// Called when the player clicks "Join Svarka" before the tied player continues.
    /// </summary>
    void RegisterSvarkaJoin(TableId tableId, PlayerId playerId);

    /// <summary>
    /// Returns all players who registered to join the svarka and clears the list atomically.
    /// </summary>
    IReadOnlyList<PlayerId> GetAndClearSvarkaJoiners(TableId tableId);

    /// <summary>
    /// Stores every Light player's ID from the Svetlo group that tied (the reference hand plus
    /// every tied challenger — see <c>SvetloOutcome.SvarkaPlayerIds</c>), so that a Svarka
    /// continuation knows to deal all of them face-up and run Svetlo evaluation instead of a
    /// normal showdown. Storing only the reference player would leave the other tied Light
    /// players silently reverted to Active on the next deal.
    /// Pass <c>null</c> to clear (non-Svetlo Svarka or after resolution).
    /// </summary>
    void StoreSvetloPlayerIds(TableId tableId, IReadOnlyList<PlayerId>? playerIds);
    IReadOnlyList<PlayerId>? GetSvetloPlayerIds(TableId tableId);

    void IncrementSvarkaCount(TableId tableId);
    int GetAndResetSvarkaCount(TableId tableId);

    /// <summary>
    /// Attempts to register a pending start-round vote from <paramref name="requesterId"/>,
    /// asking only <paramref name="askable"/> players (funded, connected seats — 0-chip and
    /// disconnected seats are never asked and never block). Returns false when a
    /// (non-stale) vote is already active for this table.
    /// </summary>
    bool TryRequestStart(TableId tableId, PlayerId requesterId, string requesterName, IReadOnlyCollection<PlayerId> askable);

    /// <summary>
    /// Records an explicit yes/no vote from <paramref name="voterId"/>.
    /// Returns false if there is no pending vote or the voter isn't in the askable set.
    /// </summary>
    bool RecordStartVote(TableId tableId, PlayerId voterId, bool accept);

    /// <summary>Returns a snapshot of the pending vote (askable players, votes so far, seconds
    /// remaining), or null if there is no pending vote.</summary>
    StartVoteSnapshot? GetStartVoteSnapshot(TableId tableId);

    /// <summary>
    /// Closes the pending vote <paramref name="voteId"/> and returns its final snapshot — or null
    /// when that vote is already closed (a concurrent finalizer took it, or a newer vote replaced
    /// it), so exactly one caller ever acts on a vote.
    /// </summary>
    StartVoteSnapshot? TakeStartVote(TableId tableId, Guid voteId);

    /// <summary>
    /// Stops asking <paramref name="playerId"/> (they left the table) in the pending vote and
    /// returns its updated snapshot — or null when there is no pending vote they were asked in.
    /// </summary>
    StartVoteSnapshot? DropFromStartVote(TableId tableId, PlayerId playerId);

    void AddRoundHistory(TableId tableId, string winnerName, string combination, decimal pot, double score);
    IReadOnlyList<RoundHistoryEntryDto> GetRoundHistory(TableId tableId);

    /// <summary>
    /// Creates a fresh <see cref="CancellationToken"/> for the reveal-choice window of the
    /// current round, cancelling and disposing any token from a previous round first.
    /// </summary>
    CancellationToken GetOrCreateRevealToken(TableId tableId);

    /// <summary>
    /// Cancels and disposes the current reveal-choice token (e.g. when a new round starts
    /// or all players have already decided before the 10-second timeout).
    /// </summary>
    void CancelRevealToken(TableId tableId);

    /// <summary>
    /// Creates a fresh <see cref="CancellationToken"/> for the current actor's turn-action
    /// backstop timer, cancelling and disposing any token from a previous actor/turn first.
    /// </summary>
    CancellationToken GetOrCreateTurnToken(TableId tableId);

    /// <summary>
    /// Cancels and disposes the current turn-action token (e.g. the actor acted before the
    /// backstop fired, or the round left a betting phase entirely).
    /// </summary>
    void CancelTurnToken(TableId tableId);
}

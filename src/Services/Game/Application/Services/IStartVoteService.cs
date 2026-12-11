using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Closes start-round votes. A vote used to close only when some client's countdown called
/// back, so a vote whose clients all went away (the requester pressed Back on a phone, the only
/// other player was a tab nobody looked at) stayed open and blocked every new request. The
/// server now closes each vote itself once its time is up; a client may still close it sooner.
/// </summary>
public interface IStartVoteService
{
    /// <summary>Closes vote <paramref name="voteId"/> by itself after <see cref="GameLimits.StartVoteTimeoutSeconds"/>.</summary>
    void ArmTimeout(TableId tableId, Guid voteId);

    /// <summary>
    /// Closes vote <paramref name="voteId"/> (a no-op if it is already closed): seats that never
    /// answered too many votes in a row are removed, and the round starts with whoever said yes,
    /// or the table is told it could not start.
    /// </summary>
    Task FinalizeAsync(Table table, Guid voteId);

    /// <summary>
    /// <paramref name="playerId"/> left the table: they stop being asked in its pending vote, and
    /// if everyone still asked has answered, the vote closes now instead of running out its time.
    /// </summary>
    Task PlayerLeftAsync(Table table, PlayerId playerId);
}

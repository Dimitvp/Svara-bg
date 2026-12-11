using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Point-in-time view of a pending start-round vote: who asked, who must decide, who has
/// decided (and how), and how many seconds remain before the round starts anyway with
/// whoever said yes. <see cref="VoteId"/> tells one vote from the next at the same table.
/// </summary>
public sealed record StartVoteSnapshot(
    Guid VoteId,
    PlayerId RequesterId,
    string RequesterName,
    IReadOnlyList<PlayerId> Askable,
    IReadOnlyDictionary<PlayerId, bool> Votes,
    int RemainingSeconds)
{
    public bool AllResponded => Votes.Count >= Askable.Count;
}

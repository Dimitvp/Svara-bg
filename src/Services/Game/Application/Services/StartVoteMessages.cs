namespace Svara.Game.Application.Services;

/// <summary>The payloads of the start-round vote's client messages.</summary>
public static class StartVoteMessages
{
    // timeoutSeconds is what is left of the vote: a client shown an open vote late counts down the rest.
    public static object Requested(string tableId, StartVoteSnapshot snapshot) => new
    {
        tableId,
        requesterId    = snapshot.RequesterId.Value.ToString(),
        requesterName  = snapshot.RequesterName,
        timeoutSeconds = snapshot.RemainingSeconds,
    };

    public static object Updated(string tableId, StartVoteSnapshot snapshot) => new
    {
        tableId,
        voters = snapshot.Askable.Select(id => new
        {
            playerId = id.Value.ToString(),
            vote     = snapshot.Votes.TryGetValue(id, out var v) ? (bool?)v : null,
        }).ToList(),
        remainingSeconds = snapshot.RemainingSeconds,
    };
}

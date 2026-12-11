namespace Svara.Identity.Application.Services;

/// <summary>
/// Which players are sitting at a Game table right now — they have chips at the table that Game
/// will pay back to their account, so the account must not be deleted meanwhile.
/// </summary>
public interface ISeatedPlayerLookup
{
    /// <summary>User ids of every seated player. Throws if the answer cannot be known.</summary>
    Task<IReadOnlySet<string>> GetSeatedPlayerIdsAsync(CancellationToken ct);
}

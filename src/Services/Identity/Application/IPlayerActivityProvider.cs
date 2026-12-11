namespace Svara.Identity.Application;

public interface IPlayerActivityProvider
{
    /// <summary>
    /// Returns the number of game rounds played by <paramref name="playerId"/> since <paramref name="since"/>.
    /// </summary>
    Task<int> GetRoundsPlayedAsync(Guid playerId, DateTimeOffset since, CancellationToken ct);
}

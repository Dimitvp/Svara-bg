using StackExchange.Redis;
using Svara.Identity.Application.Services;
using Svara.Shared.Contracts;

namespace Svara.Identity.Infrastructure;

/// <summary>
/// Reads Game's seat escrow (<see cref="SeatEscrowKey"/>): Game keeps one entry per seat, from the
/// buy-in until the player's table chips are paid back — including across a Game crash.
/// </summary>
internal sealed class RedisSeatedPlayerLookup(IConnectionMultiplexer redis) : ISeatedPlayerLookup
{
    public async Task<IReadOnlySet<string>> GetSeatedPlayerIdsAsync(CancellationToken ct)
    {
        var seated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in redis.GetEndPoints())
        {
            var server = redis.GetServer(endpoint);
            if (server.IsReplica) continue;
            await foreach (var key in server.KeysAsync(pattern: SeatEscrowKey.Pattern).WithCancellation(ct))
                if (SeatEscrowKey.TryParse(key.ToString(), out var playerId, out _))
                    seated.Add(playerId.ToString());
        }
        return seated;
    }
}

/// <summary>Local development without Redis: there is no Game seat escrow to read.</summary>
internal sealed class NoSeatedPlayerLookup : ISeatedPlayerLookup
{
    public Task<IReadOnlySet<string>> GetSeatedPlayerIdsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
}

using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;
using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure.Redis;

public sealed class SessionService : ISessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<SessionService> _logger;
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    // Atomically: if the key is unset OR already points to the same table, set it and return 1.
    // Otherwise return 0. Eliminates the TOCTOU window between the old GET + SET pattern.
    private const string TryJoinScript =
        """
        local current = redis.call('GET', KEYS[1])
        if current == false or current == ARGV[1] then
            redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
            return 1
        end
        return 0
        """;

    public SessionService(IConnectionMultiplexer redis, ILogger<SessionService> logger)
    {
        _redis  = redis;
        _logger = logger;
    }

    public async Task<bool> TryJoinTableAsync(PlayerId playerId, TableId tableId)
    {
        try
        {
            var db     = _redis.GetDatabase();
            var result = await db.ScriptEvaluateAsync(
                TryJoinScript,
                keys:   [(RedisKey)Key(playerId)],
                values: [(RedisValue)tableId.Value.ToString(), (RedisValue)(long)Ttl.TotalMilliseconds]);

            var joined = (int)result == 1;
            if (!joined)
                _logger.LogWarning("Player attempted to join table {TableId} while already seated elsewhere",
                    tableId.Value);
            return joined;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Redis error checking session for player {PlayerId} joining table {TableId}",
                playerId.Value, tableId.Value);
            return true; // fail-open: allow the join when Redis is unavailable
        }
    }

    public async Task LeaveTableAsync(PlayerId playerId)
    {
        try
        {
            await _redis.GetDatabase().KeyDeleteAsync(Key(playerId));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Redis error clearing session for player {PlayerId}", playerId.Value);
        }
    }

    public async Task ReleaseAllAsync()
    {
        var released = 0;
        foreach (var endpoint in _redis.GetEndPoints())
        {
            var server = _redis.GetServer(endpoint);
            if (server.IsReplica) continue;
            await foreach (var key in server.KeysAsync(pattern: $"{KeyPrefix}*"))
            {
                await _redis.GetDatabase().KeyDeleteAsync(key);
                released++;
            }
        }
        _logger.LogInformation("Released {Count} table lock(s) left over from before this start", released);
    }

    private const string KeyPrefix = "user-table:";

    private static string Key(PlayerId playerId) => $"{KeyPrefix}{playerId.Value}";
}

using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;
using Svara.Chat.Application.Dtos;

namespace Svara.Chat.Application.Services;

public sealed class RedisGlobalMessageBuffer : IGlobalMessageBuffer
{
    private readonly IConnectionMultiplexer _redis;

    private const string Key         = "chat:global:messages";
    private const int    MaxMessages = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public RedisGlobalMessageBuffer(IConnectionMultiplexer redis)
        => _redis = redis;

    public async Task AddAsync(GlobalChatMessage message)
    {
        var db    = _redis.GetDatabase();
        var json  = JsonSerializer.Serialize(message, JsonOptions);
        var score = (double)message.SentAt.ToUnixTimeMilliseconds();

        await db.SortedSetAddAsync(Key, json, score);
        // Keep only the newest MaxMessages: remove everything before the last MaxMessages entries.
        await db.SortedSetRemoveRangeByRankAsync(Key, 0, -(MaxMessages + 1));
    }

    public async Task<IReadOnlyList<GlobalChatMessage>> GetRecentAsync(int count = 100)
    {
        var db      = _redis.GetDatabase();
        // Rank -count..-1 selects the newest `count` entries (highest scores).
        var entries = await db.SortedSetRangeByRankAsync(Key, -count, -1);

        return entries
            .Select(e => JsonSerializer.Deserialize<GlobalChatMessage>((string)e!, JsonOptions)!)
            .ToList();
    }
}

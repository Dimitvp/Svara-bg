using System.Globalization;
using StackExchange.Redis;
using Svara.Game.Application.Services;
using Svara.Shared.Contracts;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure.Redis;

/// <summary>
/// seat-escrow:{playerId}:{tableId} → hash { amount }. No expiry: an entry lives until its chips
/// have been credited back to Identity.
/// </summary>
public sealed class RedisSeatEscrowStore(IConnectionMultiplexer redis, ILogger<RedisSeatEscrowStore> logger) : ISeatEscrowStore
{
    private const string AmountField = "amount";

    public async Task RecordAsync(PlayerId playerId, TableId tableId, decimal amount)
    {
        try
        {
            await redis.GetDatabase().HashSetAsync(Key(playerId, tableId), AmountField,
                amount.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Seat escrow write failed for {PlayerId} at {TableId}, amount {Amount} — not crash-safe until the next write",
                playerId.Value, tableId.Value, amount);
        }
    }

    public async Task RemoveAsync(PlayerId playerId, TableId tableId)
    {
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(Key(playerId, tableId));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Seat escrow delete failed for {PlayerId} at {TableId} — may be refunded again after a restart",
                playerId.Value, tableId.Value);
        }
    }

    public async Task<IReadOnlyList<SeatEscrow>> GetAllAsync()
    {
        var entries = new List<SeatEscrow>();
        var db      = redis.GetDatabase();
        foreach (var endpoint in redis.GetEndPoints())
        {
            var server = redis.GetServer(endpoint);
            if (server.IsReplica) continue;
            await foreach (var key in server.KeysAsync(pattern: SeatEscrowKey.Pattern))
            {
                var amount = await db.HashGetAsync(key, AmountField);
                if (TryParse(key.ToString(), amount, out var entry)) entries.Add(entry);
                else logger.LogError("Unreadable seat escrow entry {Key} — left in place for a manual check", key.ToString());
            }
        }
        return entries;
    }

    private static string Key(PlayerId playerId, TableId tableId) => SeatEscrowKey.For(playerId.Value, tableId.Value);

    private static bool TryParse(string key, RedisValue amount, out SeatEscrow entry)
    {
        entry = null!;
        if (!SeatEscrowKey.TryParse(key, out var playerId, out var tableId)
            || !decimal.TryParse(amount.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            return false;
        entry = new SeatEscrow(new PlayerId(playerId), new TableId(tableId), value);
        return true;
    }
}

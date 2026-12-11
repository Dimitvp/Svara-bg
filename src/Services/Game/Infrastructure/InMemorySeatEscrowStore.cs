using System.Collections.Concurrent;
using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure;

/// <summary>
/// Used when Redis is not configured (local dev without Docker, tests). Lives in the Game process,
/// so it does not survive a crash — that protection needs <see cref="Redis.RedisSeatEscrowStore"/>.
/// </summary>
public sealed class InMemorySeatEscrowStore : ISeatEscrowStore
{
    private readonly ConcurrentDictionary<(PlayerId, TableId), decimal> _entries = new();

    public Task RecordAsync(PlayerId playerId, TableId tableId, decimal amount)
    {
        _entries[(playerId, tableId)] = amount;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(PlayerId playerId, TableId tableId)
    {
        _entries.TryRemove((playerId, tableId), out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SeatEscrow>> GetAllAsync() =>
        Task.FromResult<IReadOnlyList<SeatEscrow>>(
            _entries.Select(e => new SeatEscrow(e.Key.Item1, e.Key.Item2, e.Value)).ToList());
}

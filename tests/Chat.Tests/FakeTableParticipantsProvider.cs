using System.Collections.Concurrent;
using Svara.Chat.Application.Services;

namespace Svara.Chat.Tests;

/// <summary>
/// Stands in for the Game service's participant list. Nobody is a participant of any table until a
/// test says so — the same fail-closed answer an unknown table or an unreachable Game gives.
/// </summary>
public sealed class FakeTableParticipantsProvider : ITableParticipantsProvider
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _tables = new();

    public void Add(Guid tableId, string userId) => _tables.GetOrAdd(tableId, _ => new())[userId] = 0;

    public void Remove(Guid tableId, string userId)
    {
        if (_tables.TryGetValue(tableId, out var users)) users.TryRemove(userId, out _);
    }

    public Task<IReadOnlySet<string>> GetParticipantsAsync(Guid tableId, bool fresh = false, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(
            _tables.TryGetValue(tableId, out var users) ? users.Keys.ToHashSet() : new HashSet<string>());
}

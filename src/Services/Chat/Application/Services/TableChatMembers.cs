using System.Collections.Concurrent;

namespace Svara.Chat.Application.Services;

/// <summary>
/// Which connections are in each table:{id} chat group, and whose they are. SignalR cannot list
/// a group's members, and ChatHub needs them to drop a connection whose user is no longer a
/// participant (left, kicked, banned, table deleted) before the next message goes out.
/// </summary>
public sealed class TableChatMembers
{
    // tableId → (connectionId → userId)
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, string>> _tables = new();

    public void Add(Guid tableId, string connectionId, string userId) =>
        _tables.GetOrAdd(tableId, _ => new())[connectionId] = userId;

    public void Remove(Guid tableId, string connectionId)
    {
        if (_tables.TryGetValue(tableId, out var members)) members.TryRemove(connectionId, out _);
    }

    /// <summary>Forgets a closed connection in every table it was in.</summary>
    public void RemoveConnection(string connectionId)
    {
        foreach (var members in _tables.Values) members.TryRemove(connectionId, out _);
    }

    public IReadOnlyList<(string ConnectionId, string UserId)> Of(Guid tableId) =>
        _tables.TryGetValue(tableId, out var members)
            ? members.Select(m => (m.Key, m.Value)).ToList()
            : [];
}

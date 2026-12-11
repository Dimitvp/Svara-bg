using System.Collections.Concurrent;

namespace Svara.Chat.Application.Services;

public sealed class ChatConnectionTracker : IChatConnectionTracker
{
    private readonly ConcurrentDictionary<string, string> _userToConnection = new();
    private readonly ConcurrentDictionary<string, string> _connectionToUser = new();

    public void Register(string userId, string connectionId)
    {
        _userToConnection[userId]       = connectionId;
        _connectionToUser[connectionId] = userId;
    }

    public void Unregister(string connectionId)
    {
        // Only clear the user's mapping if it still points to THIS connection: after an automatic
        // reconnect the user is already registered under the new connection id, and the server
        // can notice the old socket is dead only later (keep-alive timeout). That late
        // OnDisconnected must not make the user look offline, or DMs stop being delivered.
        if (_connectionToUser.TryRemove(connectionId, out var userId))
            _userToConnection.TryRemove(KeyValuePair.Create(userId, connectionId));
    }

    public string? GetConnectionId(string userId)
        => _userToConnection.TryGetValue(userId, out var conn) ? conn : null;

    public string? GetUserId(string connectionId)
        => _connectionToUser.TryGetValue(connectionId, out var userId) ? userId : null;

    public bool IsOnline(string userId)
        => _userToConnection.ContainsKey(userId);

    public IReadOnlyList<string> GetOnlineUserIds()
        => _userToConnection.Keys.ToList();
}

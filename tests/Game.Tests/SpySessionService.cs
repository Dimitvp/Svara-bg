using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Tests;

/// <summary>Fake one-table-at-a-time session lock for BuyInService unit tests.</summary>
public sealed class SpySessionService : ISessionService
{
    private readonly List<PlayerId> _joinCalls  = [];
    private readonly List<PlayerId> _leaveCalls = [];
    private readonly object _lock = new();

    /// <summary>What TryJoinTableAsync returns — set to false to simulate "already at another table".</summary>
    public bool AllowJoin { get; set; } = true;

    public IReadOnlyList<PlayerId> JoinCalls  { get { lock (_lock) { return _joinCalls.ToList(); } } }
    public IReadOnlyList<PlayerId> LeaveCalls { get { lock (_lock) { return _leaveCalls.ToList(); } } }

    public void Clear() { lock (_lock) { _joinCalls.Clear(); _leaveCalls.Clear(); } }

    public Task<bool> TryJoinTableAsync(PlayerId playerId, TableId tableId)
    {
        lock (_lock) { _joinCalls.Add(playerId); }
        return Task.FromResult(AllowJoin);
    }

    public Task LeaveTableAsync(PlayerId playerId)
    {
        lock (_lock) { _leaveCalls.Add(playerId); }
        return Task.CompletedTask;
    }

    public int ReleaseAllCalls { get; private set; }

    public Task ReleaseAllAsync()
    {
        lock (_lock) { ReleaseAllCalls++; }
        return Task.CompletedTask;
    }
}

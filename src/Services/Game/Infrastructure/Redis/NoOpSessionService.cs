using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure.Redis;

/// Used when Redis is not configured (local dev without Docker, or tests).
internal sealed class NoOpSessionService : ISessionService
{
    public Task<bool> TryJoinTableAsync(PlayerId playerId, TableId tableId)
        => Task.FromResult(true);

    public Task LeaveTableAsync(PlayerId playerId)
        => Task.CompletedTask;

    public Task ReleaseAllAsync()
        => Task.CompletedTask;
}

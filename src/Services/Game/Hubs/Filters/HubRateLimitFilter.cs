using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace Svara.Game.Hubs.Filters;

/// <summary>
/// Limits each SignalR connection to 20 hub method invocations per second.
/// Connections that burst above this threshold receive a HubException.
/// </summary>
public sealed class HubRateLimitFilter : IHubFilter, IDisposable
{
    // One limiter per connection — cleaned up on disconnect.
    private readonly ConcurrentDictionary<string, RateLimiter> _limiters = new();

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var connectionId = invocationContext.Context.ConnectionId;
        var limiter = _limiters.GetOrAdd(connectionId, static _ =>
            new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit          = GameLimits.HubInvocationsPerWindow,
                Window               = TimeSpan.FromSeconds(GameLimits.RateLimitWindowSeconds),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0,
                AutoReplenishment    = true
            }));

        using var lease = limiter.AttemptAcquire();
        if (!lease.IsAcquired)
            throw new HubException("Твърде много заявки. Забави се малко.");

        return await next(invocationContext);
    }

    public Task OnDisconnectedAsync(
        HubLifetimeContext context,
        Exception? exception,
        Func<HubLifetimeContext, Exception?, Task> next)
    {
        if (_limiters.TryRemove(context.Context.ConnectionId, out var limiter))
            limiter.Dispose();
        return next(context, exception);
    }

    public void Dispose()
    {
        foreach (var limiter in _limiters.Values)
            limiter.Dispose();
        _limiters.Clear();
    }
}

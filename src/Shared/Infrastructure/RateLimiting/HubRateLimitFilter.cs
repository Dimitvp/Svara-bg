using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace Svara.Shared.Infrastructure.RateLimiting;

/// <summary>Per-connection budget for SignalR hub method invocations.</summary>
/// <param name="PermitLimit">Invocations allowed in one <paramref name="Window"/>.</param>
/// <param name="Window">Length of the fixed window.</param>
public sealed record HubRateLimitOptions(int PermitLimit, TimeSpan Window);

/// <summary>
/// Limits each SignalR connection to <see cref="HubRateLimitOptions.PermitLimit"/> hub method
/// invocations per <see cref="HubRateLimitOptions.Window"/>. Connections that burst above this
/// threshold receive a HubException. Register one per service, next to its options.
/// </summary>
public sealed class HubRateLimitFilter : IHubFilter, IDisposable
{
    public const string RejectionMessage = "Твърде много заявки. Забави се малко.";

    private readonly HubRateLimitOptions _options;

    // One limiter per connection — cleaned up on disconnect.
    private readonly ConcurrentDictionary<string, RateLimiter> _limiters = new();

    public HubRateLimitFilter(HubRateLimitOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.PermitLimit, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Window, TimeSpan.Zero);
        _options = options;
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var limiter = _limiters.GetOrAdd(invocationContext.Context.ConnectionId, _ => CreateLimiter());

        using var lease = limiter.AttemptAcquire();
        if (!lease.IsAcquired)
            throw new HubException(RejectionMessage);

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

    private RateLimiter CreateLimiter() =>
        new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit          = _options.PermitLimit,
            Window               = _options.Window,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit           = 0,
            AutoReplenishment    = true,
        });
}

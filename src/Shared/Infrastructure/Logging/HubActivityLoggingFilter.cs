using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Shared.Infrastructure.Logging;

/// <summary>
/// Logs every SignalR hub invocation (method, caller, duration) at Information — the SignalR
/// equivalent of <see cref="SvaraLoggingConfiguration.UseSvaraRequestLogging"/>, since most
/// gameplay/chat actions happen over hub methods rather than REST endpoints and would otherwise
/// be invisible in the "who did what, when" activity trail. Unhandled exceptions (HubException
/// excluded — those are expected, user-facing errors) are logged at Error with the same context.
/// </summary>
public sealed class HubActivityLoggingFilter : IHubFilter
{
    private readonly ILogger<HubActivityLoggingFilter> _logger;

    public HubActivityLoggingFilter(ILogger<HubActivityLoggingFilter> logger) => _logger = logger;

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var userId = invocationContext.Context.User?.GetSubjectId() ?? "anonymous";
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var result = await next(invocationContext);
            _logger.LogInformation(
                "Hub {Method} — connection {ConnectionId}, user {UserId}, {Elapsed:0.0} ms",
                invocationContext.HubMethodName,
                invocationContext.Context.ConnectionId,
                userId,
                stopwatch.Elapsed.TotalMilliseconds);
            return result;
        }
        catch (Exception ex) when (ex is not HubException)
        {
            _logger.LogError(ex,
                "Unhandled error in hub method {Method} — connection {ConnectionId}, user {UserId}",
                invocationContext.HubMethodName,
                invocationContext.Context.ConnectionId,
                userId);
            throw;
        }
    }
}

using Svara.Admin.Domain.Enums;

namespace Svara.Admin.Application.Services;

/// <summary>
/// Performs the real effect of an approved <see cref="Domain.Entities.DualControlRequest"/>.
/// Called by <see cref="DualControlService"/> after <c>Approve()</c> succeeds but before the
/// approval is persisted, so a failed execution (e.g. Identity unreachable, target user vanished)
/// leaves the request untouched at Pending rather than recording an approval that didn't actually
/// happen.
/// </summary>
public interface IDualControlActionExecutor
{
    Task ExecuteAsync(SensitiveActionType actionType, string payloadJson, string reason, CancellationToken ct);
}

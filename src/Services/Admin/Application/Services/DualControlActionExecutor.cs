using System.Text.Json;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Enums;

namespace Svara.Admin.Application.Services;

public sealed class DualControlActionExecutor : IDualControlActionExecutor
{
    private readonly IIdentityAdminClient _identity;
    private readonly IAdminUserRepository _adminUsers;

    public DualControlActionExecutor(IIdentityAdminClient identity, IAdminUserRepository adminUsers)
    {
        _identity   = identity;
        _adminUsers = adminUsers;
    }

    public async Task ExecuteAsync(SensitiveActionType actionType, string payloadJson, string reason, CancellationToken ct)
    {
        switch (actionType)
        {
            case SensitiveActionType.BanUser:
            {
                var payload = Deserialize<BanUserPayload>(payloadJson);
                EnsureSuccess(await _identity.BanUserAsync(payload.UserId, payload.DurationDays, reason, ct));
                break;
            }
            case SensitiveActionType.UnbanUser:
            {
                var payload = Deserialize<UnbanUserPayload>(payloadJson);
                EnsureSuccess(await _identity.UnbanUserAsync(payload.UserId, reason, ct));
                break;
            }
            case SensitiveActionType.AdjustChipsAboveThreshold:
            {
                var payload = Deserialize<AdjustChipsPayload>(payloadJson);
                EnsureSuccess(await _identity.AdjustChipsAsync(payload.UserId, payload.Delta, reason, ct));
                break;
            }
            case SensitiveActionType.ResetAdminTotp:
            {
                var payload = Deserialize<ResetAdminTotpPayload>(payloadJson);
                var target = await _adminUsers.FindByIdAsync(payload.TargetAdminUserId, ct)
                    ?? throw new InvalidOperationException("Целевият admin акаунт вече не съществува.");
                target.ResetTotp();
                await _adminUsers.SaveChangesAsync(ct);
                break;
            }
            case SensitiveActionType.ChangeAdminRole:
            case SensitiveActionType.DeleteData:
                // No real operation exists yet for these two action types (no admin-role management
                // or data-deletion feature has been built). Approving one only records the decision;
                // it is deliberately a no-op rather than guessing at a destructive implementation.
                break;
        }
    }

    private static T Deserialize<T>(string payloadJson) =>
        JsonSerializer.Deserialize<T>(payloadJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidOperationException("Невалиден payload за dual control действието.");

    private static void EnsureSuccess(PlayerActionResult result)
    {
        if (result != PlayerActionResult.Success)
            throw new InvalidOperationException($"Действието не бе изпълнено в Identity: {result}.");
    }
}

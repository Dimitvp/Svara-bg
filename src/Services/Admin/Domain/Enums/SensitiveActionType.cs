namespace Svara.Admin.Domain.Enums;

/// <summary>
/// Admin operations that require a second admin's approval (dual control) before they execute,
/// per the site's four-eyes policy for high-impact actions.
/// </summary>
public enum SensitiveActionType
{
    AdjustChipsAboveThreshold,
    BanUser,
    UnbanUser,
    ChangeAdminRole,
    DeleteData,

    /// <summary>
    /// Clears another admin operator's 2FA enrollment after they lose both their authenticator and
    /// backup codes. Approved not by the requester (blocked, same as every other action) but by the
    /// locked-out operator themselves, proven via their still-valid pending-MFA token from
    /// <c>/auth/login</c> — see <c>DualControlService.ApproveTotpResetViaPendingTokenAsync</c>. This
    /// sidesteps the deadlock a strict two-operator system would otherwise hit: the requester can
    /// never approve their own request, and the locked-out target can't reach a normal session to
    /// approve it either.
    /// </summary>
    ResetAdminTotp,
}

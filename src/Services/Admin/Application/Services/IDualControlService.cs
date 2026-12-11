using Svara.Admin.Application.Dtos;

namespace Svara.Admin.Application.Services;

public interface IDualControlService
{
    Task<DualControlRequestDto> RequestAsync(
        Guid requestedByAdminUserId, CreateDualControlRequestBody body, CancellationToken ct);

    Task<List<DualControlRequestDto>> ListPendingAsync(CancellationToken ct);

    Task<DualControlRequestDto> ApproveAsync(Guid requestId, Guid approverAdminUserId, CancellationToken ct);

    Task<DualControlRequestDto> RejectAsync(
        Guid requestId, Guid approverAdminUserId, string? note, CancellationToken ct);

    /// <summary>The pending <c>ResetAdminTotp</c> request targeting whoever holds this pending-MFA
    /// token, if any — null if none exists.</summary>
    Task<PendingTotpResetResponse?> FindPendingTotpResetForAsync(string pendingToken, CancellationToken ct);

    /// <summary>
    /// Self-approval path for a <c>ResetAdminTotp</c> request: proven by the target's own still-valid
    /// pending-MFA token (issued after a correct password check) rather than a full session, since a
    /// locked-out operator by definition has no session. Refuses to approve a request that doesn't
    /// target this token's holder.
    /// </summary>
    Task ApproveTotpResetViaPendingTokenAsync(string pendingToken, Guid requestId, CancellationToken ct);
}

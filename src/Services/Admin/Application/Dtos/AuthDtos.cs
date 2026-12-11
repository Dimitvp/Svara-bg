namespace Svara.Admin.Application.Dtos;

public sealed record LoginRequest(string Email, string Password);

// Exactly one of the token fields is populated, matching the flow the client should follow next.
public sealed record LoginResponse(bool RequiresEnrollment, bool RequiresTotp, string PendingToken);

public sealed record PendingTokenRequest(string PendingToken);
public sealed record VerifyTotpRequest(string PendingToken, string Code);
public sealed record SessionResponse(string SessionToken, string DisplayName);

public sealed record ReauthRequest(string Password);
public sealed record StepUpResponse(string StepUpToken);

public sealed record BeginEnrollmentResponse(string OtpAuthUri, string ManualEntrySecret);
public sealed record ConfirmEnrollmentRequest(string PendingToken, string Code);
public sealed record ConfirmEnrollmentResponse(string SessionToken, string[] BackupCodes);

public sealed record VerifyBackupCodeRequest(string PendingToken, string Code);

/// <summary>A pending <c>ResetAdminTotp</c> dual-control request targeting the caller, if any exists.</summary>
public sealed record PendingTotpResetResponse(
    Guid? RequestId, string? RequestedByDisplayName, string? Reason, DateTimeOffset? CreatedAt);

public sealed record ApproveTotpResetRequest(string PendingToken, Guid RequestId);

/// <summary>Payload shape for a <c>SensitiveActionType.ResetAdminTotp</c> dual-control request.</summary>
public sealed record ResetAdminTotpPayload(Guid TargetAdminUserId);

public sealed record AdminUserSummaryDto(Guid Id, string Email, string DisplayName);

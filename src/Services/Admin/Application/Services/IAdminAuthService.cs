using Svara.Admin.Application.Dtos;

namespace Svara.Admin.Application.Services;

public interface IAdminAuthService
{
    Task<LoginResponse> LoginAsync(string email, string password, CancellationToken ct);
    Task<BeginEnrollmentResponse> BeginEnrollmentAsync(string pendingToken, CancellationToken ct);
    Task<ConfirmEnrollmentResponse> ConfirmEnrollmentAsync(string pendingToken, string code, CancellationToken ct);
    Task<SessionResponse> VerifyTotpAsync(string pendingToken, string code, CancellationToken ct);
    Task<SessionResponse> VerifyBackupCodeAsync(string pendingToken, string code, CancellationToken ct);
    Task<StepUpResponse> ReauthAsync(Guid adminUserId, string password, CancellationToken ct);
}

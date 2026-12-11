using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Exceptions;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Admin.Application.Endpoints;

internal static class AdminAuthEndpoints
{
    internal static WebApplication MapAdminAuth(this WebApplication app)
    {
        var group = app.MapGroup("/auth");

        group.MapPost("/login", Login);
        group.MapPost("/login/verify-totp", VerifyTotp);
        group.MapPost("/login/verify-backup-code", VerifyBackupCode);
        group.MapPost("/login/pending-totp-reset", GetPendingTotpReset);
        group.MapPost("/login/approve-totp-reset", ApproveTotpReset);
        group.MapPost("/enroll/begin", BeginEnrollment);
        group.MapPost("/enroll/confirm", ConfirmEnrollment);
        group.MapPost("/reauth", Reauth).RequireAuthorization("AdminSession");

        return app;
    }

    private static async Task<IResult> Login(LoginRequest request, IAdminAuthService auth, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await auth.LoginAsync(request.Email, request.Password, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    private static async Task<IResult> VerifyTotp(VerifyTotpRequest request, IAdminAuthService auth, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await auth.VerifyTotpAsync(request.PendingToken, request.Code, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    private static async Task<IResult> VerifyBackupCode(
        VerifyBackupCodeRequest request, IAdminAuthService auth, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await auth.VerifyBackupCodeAsync(request.PendingToken, request.Code, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    // These two accept a pendingToken (post-password, pre-2FA) rather than an AdminSession, on
    // purpose: someone locked out of both their authenticator and their backup codes has no session
    // to authenticate with — the whole point is recovery for exactly that person. See
    // SensitiveActionType.ResetAdminTotp and DualControlService for how a teammate's request gets
    // approved without letting the locked-out operator approve their own request.
    private static async Task<IResult> GetPendingTotpReset(
        PendingTokenRequest request, IDualControlService dualControl, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await dualControl.FindPendingTotpResetForAsync(request.PendingToken, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    private static async Task<IResult> ApproveTotpReset(
        ApproveTotpResetRequest request, IDualControlService dualControl, CancellationToken ct)
    {
        try
        {
            await dualControl.ApproveTotpResetViaPendingTokenAsync(request.PendingToken, request.RequestId, ct);
            return Results.NoContent();
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
        catch (InvalidOperationException ex)
        {
            // DualControlRequest.Approve() throws this for "already resolved", "expired", or
            // "requester can't approve their own request" — same mapping DualControlEndpoints.Approve
            // uses for the session-based approval path.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static async Task<IResult> BeginEnrollment(
        PendingTokenRequest request, IAdminAuthService auth, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await auth.BeginEnrollmentAsync(request.PendingToken, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    private static async Task<IResult> ConfirmEnrollment(
        ConfirmEnrollmentRequest request, IAdminAuthService auth, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await auth.ConfirmEnrollmentAsync(request.PendingToken, request.Code, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }

    private static async Task<IResult> Reauth(
        ReauthRequest request, HttpContext http, IAdminAuthService auth, CancellationToken ct)
    {
        var adminUserId = http.User.GetSubjectId();
        if (!Guid.TryParse(adminUserId, out var id))
            return Results.Unauthorized();

        try
        {
            return Results.Ok(await auth.ReauthAsync(id, request.Password, ct));
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }
}

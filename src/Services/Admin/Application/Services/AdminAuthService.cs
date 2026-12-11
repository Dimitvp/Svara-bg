using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Domain.Enums;
using Svara.Admin.Domain.Exceptions;
using Svara.Admin.Domain.Services;

namespace Svara.Admin.Application.Services;

public sealed class AdminAuthService : IAdminAuthService
{
    private const int BackupCodeCount = 10;
    private static readonly TimeSpan PendingTokenLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SessionLifetime      = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan StepUpLifetime       = TimeSpan.FromMinutes(5);

    private readonly IAdminUserRepository            _adminUsers;
    private readonly IJwtTokenService                _tokens;
    private readonly ISecretProtector                _secretProtector;
    private readonly ITotpCodeGenerator               _totp;
    private readonly TimeProvider                     _time;
    private readonly PasswordHasher<AdminUser>        _passwordHasher = new();

    public AdminAuthService(
        IAdminUserRepository adminUsers,
        IJwtTokenService tokens,
        ISecretProtector secretProtector,
        ITotpCodeGenerator totp,
        TimeProvider time)
    {
        _adminUsers      = adminUsers;
        _tokens          = tokens;
        _secretProtector = secretProtector;
        _totp            = totp;
        _time            = time;
    }

    public async Task<LoginResponse> LoginAsync(string email, string password, CancellationToken ct)
    {
        var user = await _adminUsers.FindByEmailAsync(email, ct);
        if (user is null || !user.IsActive)
            throw new InvalidCredentialsException();

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
            throw new InvalidCredentialsException();

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.ChangePasswordHash(_passwordHasher.HashPassword(user, password));
            await _adminUsers.SaveChangesAsync(ct);
        }

        var pendingToken = _tokens.IssueToken(user, AdminTokenPurpose.MfaPending, PendingTokenLifetime);
        var requiresEnrollment = !user.TotpEnabled;
        return new LoginResponse(requiresEnrollment, !requiresEnrollment, pendingToken);
    }

    public async Task<BeginEnrollmentResponse> BeginEnrollmentAsync(string pendingToken, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);
        if (user.TotpEnabled)
            throw new TotpAlreadyEnabledException();

        var secret = _totp.GenerateSecret();
        user.BeginTotpEnrollment(_secretProtector.Encrypt(secret));
        await _adminUsers.SaveChangesAsync(ct);

        var otpAuthUri = _totp.BuildOtpAuthUri("Svara Admin", user.Email, secret);
        return new BeginEnrollmentResponse(otpAuthUri, _totp.ToManualEntryFormat(secret));
    }

    public async Task<ConfirmEnrollmentResponse> ConfirmEnrollmentAsync(
        string pendingToken, string code, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);
        if (user.TotpEnabled)
            throw new TotpAlreadyEnabledException();
        if (user.TotpSecretEncrypted is null)
            throw new InvalidPendingTokenException();

        var decrypted = _secretProtector.Decrypt(user.TotpSecretEncrypted);
        var currentStep = CurrentTimeStep();

        if (!user.ConfirmTotpEnrollment(code, decrypted, currentStep, _totp))
            throw new InvalidTotpCodeException();

        var backupCodes = GenerateBackupCodes();
        user.SetBackupCodeHashes([.. backupCodes.Select(HashBackupCode)]);
        await _adminUsers.SaveChangesAsync(ct);

        var sessionToken = _tokens.IssueToken(user, AdminTokenPurpose.Session, SessionLifetime);
        return new ConfirmEnrollmentResponse(sessionToken, [.. backupCodes]);
    }

    public async Task<SessionResponse> VerifyTotpAsync(string pendingToken, string code, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);
        if (user.TotpSecretEncrypted is null)
            throw new InvalidPendingTokenException();

        var decrypted = _secretProtector.Decrypt(user.TotpSecretEncrypted);
        var now = _time.GetUtcNow();
        var result = user.VerifyTotpCode(code, decrypted, CurrentTimeStep(), _totp, now);

        await _adminUsers.SaveChangesAsync(ct);

        switch (result)
        {
            case TotpVerificationResult.Success:
                var sessionToken = _tokens.IssueToken(user, AdminTokenPurpose.Session, SessionLifetime);
                return new SessionResponse(sessionToken, user.DisplayName);
            case TotpVerificationResult.LockedOut:
                throw new TotpLockedException();
            default:
                throw new InvalidTotpCodeException();
        }
    }

    public async Task<SessionResponse> VerifyBackupCodeAsync(string pendingToken, string code, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);
        var now = _time.GetUtcNow();
        var result = user.TryConsumeBackupCode(HashBackupCode(NormalizeBackupCode(code)), now);

        await _adminUsers.SaveChangesAsync(ct);

        switch (result)
        {
            case TotpVerificationResult.Success:
                var sessionToken = _tokens.IssueToken(user, AdminTokenPurpose.Session, SessionLifetime);
                return new SessionResponse(sessionToken, user.DisplayName);
            case TotpVerificationResult.LockedOut:
                throw new TotpLockedException();
            default:
                throw new InvalidBackupCodeException();
        }
    }

    public async Task<StepUpResponse> ReauthAsync(Guid adminUserId, string password, CancellationToken ct)
    {
        var user = await _adminUsers.FindByIdAsync(adminUserId, ct)
            ?? throw new InvalidCredentialsException();

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
            throw new InvalidCredentialsException();

        var stepUpToken = _tokens.IssueToken(user, AdminTokenPurpose.StepUp, StepUpLifetime);
        return new StepUpResponse(stepUpToken);
    }

    private async Task<AdminUser> ResolvePendingUserAsync(string pendingToken, CancellationToken ct)
    {
        var claims = _tokens.Validate(pendingToken);
        if (claims is not { Purpose: AdminTokenPurpose.MfaPending } valid)
            throw new InvalidPendingTokenException();

        return await _adminUsers.FindByIdAsync(valid.AdminUserId, ct)
            ?? throw new InvalidPendingTokenException();
    }

    private long CurrentTimeStep() => _time.GetUtcNow().ToUnixTimeSeconds() / 30;

    private static List<string> GenerateBackupCodes() =>
        [.. Enumerable.Range(0, BackupCodeCount).Select(_ => RandomNumberGenerator.GetHexString(10, lowercase: true))];

    private static string HashBackupCode(string code) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code)));

    // Codes are generated lowercase hex (see GenerateBackupCodes); forgive stray whitespace/casing
    // from whatever the operator pasted or typed back in.
    private static string NormalizeBackupCode(string code) => code.Trim().ToLowerInvariant();
}

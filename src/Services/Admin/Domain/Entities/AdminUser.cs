using Svara.Admin.Domain.Enums;
using Svara.Admin.Domain.Services;

namespace Svara.Admin.Domain.Entities;

/// <summary>
/// An admin operator account. Deliberately separate from player <c>ApplicationUser</c> accounts in
/// Identity. A compromised player account must never grant admin capability, and vice versa.
/// </summary>
public sealed class AdminUser
{
    private const int MaxFailedTotpAttempts = 5;
    private static readonly TimeSpan TotpLockoutDuration = TimeSpan.FromMinutes(5);

    public Guid Id { get; private set; }
    public string Email { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }

    public string? TotpSecretEncrypted { get; private set; }
    public bool TotpEnabled { get; private set; }

    // Highest 30-second time step already accepted. A code is only valid once, forever: since
    // steps only move forward, comparing against this single counter blocks replay without ever
    // needing to store the codes themselves. -1 means "no code accepted yet".
    public long LastUsedTotpTimeStep { get; private set; } = -1;
    public int FailedTotpAttempts { get; private set; }
    public DateTimeOffset? TotpLockedUntil { get; private set; }

    private List<string> _backupCodeHashes = [];
    public IReadOnlyList<string> BackupCodeHashes => _backupCodeHashes;

    // EF-mapped as a single delimited column (private, not part of the public API). Simpler and
    // less error-prone than configuring EF's primitive-collection/backing-field mapping for a list
    // that is at most 10 short hex strings.
    private string BackupCodeHashesRaw
    {
        get => string.Join(',', _backupCodeHashes);
        set => _backupCodeHashes = value.Length == 0 ? [] : [.. value.Split(',')];
    }

    private AdminUser() { } // EF Core

    public static AdminUser Create(string email, string displayName, string passwordHash) => new()
    {
        Id           = Guid.NewGuid(),
        Email        = email,
        DisplayName  = displayName,
        PasswordHash = passwordHash,
        CreatedAt    = DateTimeOffset.UtcNow,
    };

    public void ChangePasswordHash(string newPasswordHash) => PasswordHash = newPasswordHash;

    public void Deactivate() => IsActive = false;

    /// <summary>
    /// Starts (or restarts) TOTP enrollment: stores the newly generated secret but does not yet mark
    /// 2FA as enabled. <see cref="ConfirmTotpEnrollment"/> must first prove the operator's
    /// authenticator app produces a matching code for the secret just issued. Backup codes are only
    /// generated once that proof succeeds (see <see cref="SetBackupCodeHashes"/>), so none are ever
    /// shown for a 2FA setup that was abandoned mid-way.
    /// </summary>
    public void BeginTotpEnrollment(string encryptedSecret)
    {
        TotpSecretEncrypted  = encryptedSecret;
        TotpEnabled          = false;
        LastUsedTotpTimeStep = -1;
        FailedTotpAttempts   = 0;
        TotpLockedUntil      = null;
        _backupCodeHashes.Clear();
    }

    public void SetBackupCodeHashes(IReadOnlyList<string> backupCodeHashes)
    {
        _backupCodeHashes.Clear();
        _backupCodeHashes.AddRange(backupCodeHashes);
    }

    /// <summary>
    /// Verifies the first code from a freshly enrolled authenticator and, only on success, flips
    /// <see cref="TotpEnabled"/> on. Bypasses the "must already be enabled" gate in
    /// <see cref="VerifyTotpCode"/>. At this point 2FA is not enabled yet, that's what this call
    /// proves is safe to do.
    /// </summary>
    public bool ConfirmTotpEnrollment(
        string code, byte[] decryptedSecret, long currentTimeStep, ITotpCodeGenerator generator)
    {
        if (!TryConsumeTotpCode(code, decryptedSecret, currentTimeStep, generator))
            return false;

        TotpEnabled = true;
        return true;
    }

    public bool IsTotpLocked(DateTimeOffset now) => TotpLockedUntil is { } until && until > now;

    /// <summary>
    /// Validates a 6-digit code against the enrolled secret, accepting a ±1 step window (±30s) for
    /// clock drift between the operator's phone and the server. Enforces single-use via
    /// <see cref="LastUsedTotpTimeStep"/> and locks the account out for
    /// <see cref="TotpLockoutDuration"/> after <see cref="MaxFailedTotpAttempts"/> wrong codes, since
    /// 6 digits (1,000,000 combinations) is brute-forceable without throttling.
    /// </summary>
    public TotpVerificationResult VerifyTotpCode(
        string code, byte[] decryptedSecret, long currentTimeStep, ITotpCodeGenerator generator, DateTimeOffset now)
    {
        if (!TotpEnabled)
            return TotpVerificationResult.NotEnabled;

        if (IsTotpLocked(now))
            return TotpVerificationResult.LockedOut;

        if (TryConsumeTotpCode(code, decryptedSecret, currentTimeStep, generator))
        {
            FailedTotpAttempts = 0;
            TotpLockedUntil    = null;
            return TotpVerificationResult.Success;
        }

        FailedTotpAttempts++;
        if (FailedTotpAttempts >= MaxFailedTotpAttempts)
        {
            TotpLockedUntil    = now.Add(TotpLockoutDuration);
            FailedTotpAttempts = 0;
        }

        return TotpVerificationResult.InvalidCode;
    }

    private bool TryConsumeTotpCode(string code, byte[] decryptedSecret, long currentTimeStep, ITotpCodeGenerator generator)
    {
        for (var step = currentTimeStep - 1; step <= currentTimeStep + 1; step++)
        {
            if (step <= LastUsedTotpTimeStep)
                continue; // already used (or before enrollment): never re-accepted

            if (generator.GenerateCode(decryptedSecret, step) != code)
                continue;

            LastUsedTotpTimeStep = step;
            return true;
        }

        return false;
    }

    /// <summary>Consumes a matching backup code (single use), for when the phone/authenticator is lost.</summary>
    public bool ConsumeBackupCode(string matchingHash) => _backupCodeHashes.Remove(matchingHash);

    /// <summary>
    /// Backup-code login, sharing the same lockout counter as <see cref="VerifyTotpCode"/> — a wrong
    /// backup code counts toward the same 5-attempt lockout as a wrong TOTP code, since both are
    /// alternate proofs of the same second factor.
    /// </summary>
    public TotpVerificationResult TryConsumeBackupCode(string hashedCode, DateTimeOffset now)
    {
        if (IsTotpLocked(now))
            return TotpVerificationResult.LockedOut;

        if (ConsumeBackupCode(hashedCode))
        {
            FailedTotpAttempts = 0;
            TotpLockedUntil    = null;
            return TotpVerificationResult.Success;
        }

        FailedTotpAttempts++;
        if (FailedTotpAttempts >= MaxFailedTotpAttempts)
        {
            TotpLockedUntil    = now.Add(TotpLockoutDuration);
            FailedTotpAttempts = 0;
        }

        return TotpVerificationResult.InvalidCode;
    }

    /// <summary>
    /// Clears 2FA enrollment entirely (secret, backup codes, lockout state) so the next login prompts
    /// for fresh enrollment. Used by the dual-control TOTP reset flow when an operator loses both
    /// their authenticator and their backup codes — see <c>DualControlActionExecutor</c>.
    /// </summary>
    public void ResetTotp()
    {
        TotpSecretEncrypted  = null;
        TotpEnabled          = false;
        LastUsedTotpTimeStep = -1;
        FailedTotpAttempts   = 0;
        TotpLockedUntil      = null;
        _backupCodeHashes.Clear();
    }
}

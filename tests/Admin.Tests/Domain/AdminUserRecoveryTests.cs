namespace Svara.Admin.Tests.Domain;

/// <summary>
/// Covers the two 2FA-recovery paths added alongside the "admin locked themselves out" incident:
/// backup-code login (<see cref="AdminUser.TryConsumeBackupCode"/>) and the full-enrollment reset a
/// dual-control-approved teammate request performs (<see cref="AdminUser.ResetTotp"/>).
/// </summary>
public class AdminUserRecoveryTests
{
    [Fact]
    public void TryConsumeBackupCode_MatchingHash_SucceedsAndConsumesIt()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.SetBackupCodeHashes(["code-hash-1", "code-hash-2"]);

        var result = user.TryConsumeBackupCode("code-hash-1", DateTimeOffset.UtcNow);

        result.Should().Be(TotpVerificationResult.Success);
        user.BackupCodeHashes.Should().NotContain("code-hash-1");
        user.BackupCodeHashes.Should().Contain("code-hash-2");
    }

    [Fact]
    public void TryConsumeBackupCode_SameCodeUsedTwice_SecondAttemptIsRejected()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.SetBackupCodeHashes(["code-hash-1"]);
        var now = DateTimeOffset.UtcNow;

        var first  = user.TryConsumeBackupCode("code-hash-1", now);
        var second = user.TryConsumeBackupCode("code-hash-1", now);

        first.Should().Be(TotpVerificationResult.Success);
        second.Should().Be(TotpVerificationResult.InvalidCode, "a backup code must never be accepted twice");
    }

    [Fact]
    public void TryConsumeBackupCode_WrongCode_IsRejected()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.SetBackupCodeHashes(["code-hash-1"]);

        var result = user.TryConsumeBackupCode("wrong-hash", DateTimeOffset.UtcNow);

        result.Should().Be(TotpVerificationResult.InvalidCode);
    }

    [Fact]
    public void TryConsumeBackupCode_SharesTheSameLockoutCounterAsTotp_FiveWrongAttemptsLocksTheAccount()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.SetBackupCodeHashes(["code-hash-1"]);
        var now = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 5; attempt++)
            user.TryConsumeBackupCode("wrong-hash", now).Should().Be(TotpVerificationResult.InvalidCode);

        user.IsTotpLocked(now).Should().BeTrue();

        var result = user.TryConsumeBackupCode("code-hash-1", now);
        result.Should().Be(TotpVerificationResult.LockedOut, "even a correct backup code must not bypass the brute-force lockout");
    }

    [Fact]
    public void ResetTotp_ClearsEnrollmentBackupCodesAndLockoutState()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.BeginTotpEnrollment("encrypted-secret");
        var generator = Substitute.For<ITotpCodeGenerator>();
        generator.GenerateCode(Arg.Any<byte[]>(), Arg.Any<long>()).Returns("123456");
        user.ConfirmTotpEnrollment("123456", [1, 2, 3, 4], 0, generator).Should().BeTrue();
        user.TotpEnabled.Should().BeTrue(); // sanity check on the fixture itself

        user.ResetTotp();

        user.TotpEnabled.Should().BeFalse();
        user.LastUsedTotpTimeStep.Should().Be(-1);
        user.BackupCodeHashes.Should().BeEmpty();
        user.IsTotpLocked(DateTimeOffset.UtcNow).Should().BeFalse();
    }
}

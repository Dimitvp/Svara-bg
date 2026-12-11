namespace Svara.Admin.Tests.Domain;

/// <summary>
/// Covers the replay-protection design discussed with the product owner: a TOTP code must never be
/// accepted twice, without needing to store every code ever used (see AdminUser.LastUsedTotpTimeStep).
/// </summary>
public class AdminUserTotpTests
{
    private static readonly byte[] Secret = [1, 2, 3, 4];

    [Fact]
    public void ConfirmTotpEnrollment_WithCorrectCode_EnablesTotpAndConsumesTheStep()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.BeginTotpEnrollment("encrypted-secret");
        var generator = FakeGenerator();

        var confirmed = user.ConfirmTotpEnrollment(CodeForStep(100), Secret, 100, generator);

        confirmed.Should().BeTrue();
        user.TotpEnabled.Should().BeTrue();
        user.LastUsedTotpTimeStep.Should().Be(100);
    }

    [Fact]
    public void ConfirmTotpEnrollment_WithWrongCode_LeavesTotpDisabled()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.BeginTotpEnrollment("encrypted-secret");
        var generator = FakeGenerator();

        var confirmed = user.ConfirmTotpEnrollment("999999-wrong", Secret, 100, generator);

        confirmed.Should().BeFalse();
        user.TotpEnabled.Should().BeFalse();
    }

    [Fact]
    public void VerifyTotpCode_BeforeEnrollment_ReturnsNotEnabled()
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        var generator = FakeGenerator();

        var result = user.VerifyTotpCode(CodeForStep(1), Secret, 1, generator, DateTimeOffset.UtcNow);

        result.Should().Be(TotpVerificationResult.NotEnabled);
    }

    [Fact]
    public void VerifyTotpCode_SameCodeUsedTwice_SecondAttemptIsRejected()
    {
        var user = EnabledUser(out var generator);
        var now = DateTimeOffset.UtcNow;

        var first  = user.VerifyTotpCode(CodeForStep(100), Secret, 100, generator, now);
        var second = user.VerifyTotpCode(CodeForStep(100), Secret, 100, generator, now);

        first.Should().Be(TotpVerificationResult.Success);
        second.Should().Be(TotpVerificationResult.InvalidCode, "a code must never be accepted twice, even seconds later");
    }

    [Fact]
    public void VerifyTotpCode_OneStepOfClockDrift_IsAccepted()
    {
        var user = EnabledUser(out var generator);

        // Server's clock is one 30s step ahead of the phone's, still within the tolerated window.
        var result = user.VerifyTotpCode(CodeForStep(100), Secret, 101, generator, DateTimeOffset.UtcNow);

        result.Should().Be(TotpVerificationResult.Success);
    }

    [Fact]
    public void VerifyTotpCode_TwoStepsOfClockDrift_IsRejected()
    {
        var user = EnabledUser(out var generator);

        var result = user.VerifyTotpCode(CodeForStep(100), Secret, 102, generator, DateTimeOffset.UtcNow);

        result.Should().Be(TotpVerificationResult.InvalidCode);
    }

    [Fact]
    public void VerifyTotpCode_FiveWrongAttempts_LocksAccountAndRejectsEvenTheCorrectCodeAfterward()
    {
        var user = EnabledUser(out var generator);
        var now = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 5; attempt++)
            user.VerifyTotpCode("000000-wrong", Secret, 100, generator, now).Should().Be(TotpVerificationResult.InvalidCode);

        user.IsTotpLocked(now).Should().BeTrue();

        var result = user.VerifyTotpCode(CodeForStep(100), Secret, 100, generator, now);

        result.Should().Be(TotpVerificationResult.LockedOut, "even a correct code must not bypass the brute-force lockout");
    }

    [Fact]
    public void VerifyTotpCode_AfterLockoutExpires_AcceptsAFreshCodeAgain()
    {
        var user = EnabledUser(out var generator);
        var now = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 5; attempt++)
            user.VerifyTotpCode("000000-wrong", Secret, 100, generator, now);

        var afterLockout = now.AddMinutes(6);
        var result = user.VerifyTotpCode(CodeForStep(200), Secret, 200, generator, afterLockout);

        result.Should().Be(TotpVerificationResult.Success);
    }

    private static AdminUser EnabledUser(out ITotpCodeGenerator generator)
    {
        var user = AdminUser.Create("a@svara.bg", "Admin", "hash");
        user.BeginTotpEnrollment("encrypted-secret");
        generator = FakeGenerator();
        // Enrollment consumes an early step, well before any step the test itself will exercise.
        // Must stay >= 0: LastUsedTotpTimeStep starts at -1, so a negative step here would already
        // look "used" by the sentinel itself and ConfirmTotpEnrollment would (correctly) reject it.
        user.ConfirmTotpEnrollment(CodeForStep(0), Secret, 0, generator).Should().BeTrue();
        return user;
    }

    private static ITotpCodeGenerator FakeGenerator()
    {
        var generator = Substitute.For<ITotpCodeGenerator>();
        generator.GenerateCode(Arg.Any<byte[]>(), Arg.Any<long>())
            .Returns(call => CodeForStep((long)call[1]));
        return generator;
    }

    private static string CodeForStep(long step) => (((step % 1_000_000) + 1_000_000) % 1_000_000).ToString("D6");
}

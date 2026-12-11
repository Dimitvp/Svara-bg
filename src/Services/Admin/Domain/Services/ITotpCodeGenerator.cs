namespace Svara.Admin.Domain.Services;

/// <summary>
/// Pure RFC 6238 TOTP computation: given a secret and a 30-second time step index, deterministically
/// derives the 6-digit code for that step. Holds no state and does no I/O: replay protection and
/// secret storage/decryption are handled elsewhere (<see cref="Entities.AdminUser"/> and the secret
/// protector, respectively), which keeps this interface trivial to fake in unit tests.
/// </summary>
public interface ITotpCodeGenerator
{
    string GenerateCode(byte[] secret, long timeStep);

    /// <summary>Generates a new random TOTP secret suitable for RFC 6238 (160-bit / 20 bytes).</summary>
    byte[] GenerateSecret();

    /// <summary>Builds the <c>otpauth://totp/...</c> URI an authenticator app scans as a QR code.</summary>
    string BuildOtpAuthUri(string issuer, string accountEmail, byte[] secret);

    /// <summary>Base32 form of the secret, for manual entry when a QR code can't be scanned.</summary>
    string ToManualEntryFormat(byte[] secret);
}

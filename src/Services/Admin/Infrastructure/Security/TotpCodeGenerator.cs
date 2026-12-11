using System.Web;
using OtpNet;
using Svara.Admin.Domain.Services;

namespace Svara.Admin.Infrastructure.Security;

/// <summary>RFC 6238 TOTP via Otp.NET, the only place in the service that depends on that library.</summary>
public sealed class TotpCodeGenerator : ITotpCodeGenerator
{
    private const int SecretLengthBytes = 20; // 160-bit, the RFC 6238 recommended size
    private const int Digits = 6;
    private const int PeriodSeconds = 30;

    public string GenerateCode(byte[] secret, long timeStep)
    {
        var totp = new Totp(secret, step: PeriodSeconds, totpSize: Digits);
        var timestamp = DateTimeOffset.FromUnixTimeSeconds(timeStep * PeriodSeconds).UtcDateTime;
        return totp.ComputeTotp(timestamp);
    }

    public byte[] GenerateSecret() => KeyGeneration.GenerateRandomKey(SecretLengthBytes);

    public string BuildOtpAuthUri(string issuer, string accountEmail, byte[] secret)
    {
        var label = Uri.EscapeDataString($"{issuer}:{accountEmail}");
        var query = HttpUtility.ParseQueryString(string.Empty);
        query["secret"] = Base32Encoding.ToString(secret);
        query["issuer"] = issuer;
        query["digits"] = Digits.ToString();
        query["period"] = PeriodSeconds.ToString();
        query["algorithm"] = "SHA1";
        return $"otpauth://totp/{label}?{query}";
    }

    public string ToManualEntryFormat(byte[] secret) => Base32Encoding.ToString(secret);
}

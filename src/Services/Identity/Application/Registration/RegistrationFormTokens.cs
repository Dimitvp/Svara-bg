using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Svara.Identity.Application.Registration;

public enum FormTokenStatus { Valid, Invalid, SubmittedTooFast, Expired }

/// <summary>
/// Issues a signed "form opened at" timestamp when a registration form is shown, and checks it on
/// submit. Bots that post straight to the API either have no token or submit within milliseconds.
/// </summary>
public sealed class RegistrationFormTokens
{
    private readonly IDataProtector _protector;
    private readonly TimeProvider _time;
    private readonly RegistrationProtectionOptions _options;

    public RegistrationFormTokens(
        IDataProtectionProvider dataProtection,
        TimeProvider time,
        IOptions<RegistrationProtectionOptions> options)
    {
        _protector = dataProtection.CreateProtector("Svara.Identity.RegistrationForm");
        _time      = time;
        _options   = options.Value;
    }

    public string Issue() =>
        _protector.Protect(_time.GetUtcNow().UtcTicks.ToString(CultureInfo.InvariantCulture));

    public FormTokenStatus Check(string? token)
    {
        if (string.IsNullOrEmpty(token) || !TryReadIssuedAt(token, out var issuedAt))
            return FormTokenStatus.Invalid;

        var age = _time.GetUtcNow() - issuedAt;
        if (age < _options.MinimumFillTime) return FormTokenStatus.SubmittedTooFast;
        if (age > _options.FormLifetime)    return FormTokenStatus.Expired;
        return FormTokenStatus.Valid;
    }

    private bool TryReadIssuedAt(string token, out DateTimeOffset issuedAt)
    {
        issuedAt = default;
        try
        {
            if (!long.TryParse(_protector.Unprotect(token), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
                return false;
            issuedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (CryptographicException)
        {
            // Tampered, or signed with a key this instance no longer has (e.g. after a redeploy).
            return false;
        }
    }
}

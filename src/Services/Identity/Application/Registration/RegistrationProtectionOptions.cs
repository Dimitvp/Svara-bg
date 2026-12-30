namespace Svara.Identity.Application.Registration;

/// <summary>
/// Bot protection for account creation (section "RegistrationProtection"); the Turnstile keys also
/// cover the other forms that send email (contact, forgot password, confirmation resend). They come
/// from the environment (<c>RegistrationProtection__TurnstileSiteKey</c> / <c>__TurnstileSecretKey</c>);
/// without the secret, the Turnstile check is off and the other checks still apply.
/// </summary>
public sealed class RegistrationProtectionOptions
{
    public const string SectionName = "RegistrationProtection";

    /// <summary>A form submitted faster than this after it was opened is treated as a bot.</summary>
    public TimeSpan MinimumFillTime { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>How long an opened registration form stays valid.</summary>
    public TimeSpan FormLifetime { get; set; } = TimeSpan.FromHours(2);

    /// <summary>Accounts that may be created from one IP address per hour.</summary>
    public int MaxRegistrationsPerIpPerHour { get; set; } = 3;

    public string? TurnstileSiteKey   { get; set; }
    public string? TurnstileSecretKey { get; set; }

    public bool IsTurnstileEnabled =>
        !string.IsNullOrWhiteSpace(TurnstileSiteKey) && !string.IsNullOrWhiteSpace(TurnstileSecretKey);
}

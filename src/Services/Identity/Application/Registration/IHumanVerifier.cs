namespace Svara.Identity.Application.Registration;

/// <summary>Checks a CAPTCHA-style proof that a real person filled in the form.</summary>
public interface IHumanVerifier
{
    Task<bool> VerifyAsync(string? token, string remoteIp, CancellationToken ct);
}

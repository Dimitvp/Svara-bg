using Microsoft.Extensions.Options;

namespace Svara.Identity.Application.Registration;

/// <summary>What a registration form sends along to prove a person filled it in.</summary>
public interface IRegistrationProof
{
    string? FormToken      { get; }
    string? TurnstileToken { get; }

    /// <summary>Honeypot: hidden from people, so only bots fill it in.</summary>
    string? Website        { get; }
}

public sealed record RegistrationRejection(int StatusCode, string Message, string Reason);

/// <summary>What a registration form needs when it opens. The site key is null while Turnstile is off.</summary>
public sealed record RegistrationForm(string FormToken, string? TurnstileSiteKey);

/// <summary>
/// Every bot check an account creation must pass, shared by direct registration and the
/// guest upgrade (both create a real account and send a confirmation email to any address).
/// </summary>
public sealed class RegistrationGuard
{
    private const string GenericFailure = "Регистрацията не успя. Опресни страницата и опитай отново.";

    private readonly RegistrationFormTokens _formTokens;
    private readonly RegistrationThrottle _throttle;
    private readonly IHumanVerifier _humanVerifier;
    private readonly RegistrationProtectionOptions _options;

    public RegistrationGuard(
        RegistrationFormTokens formTokens,
        RegistrationThrottle throttle,
        IHumanVerifier humanVerifier,
        IOptions<RegistrationProtectionOptions> options)
    {
        _formTokens    = formTokens;
        _throttle      = throttle;
        _humanVerifier = humanVerifier;
        _options       = options.Value;
    }

    public RegistrationForm OpenForm() =>
        new(_formTokens.Issue(), _options.IsTurnstileEnabled ? _options.TurnstileSiteKey : null);

    /// <returns>The rejection, or <c>null</c> when the registration may go ahead.</returns>
    public async Task<RegistrationRejection?> CheckAsync(IRegistrationProof proof, string ip, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(proof.Website))
            return new(StatusCodes.Status400BadRequest, GenericFailure, "honeypot");

        if (_throttle.IsExhausted(ip))
            return new(StatusCodes.Status429TooManyRequests,
                "Твърде много регистрации от твоя адрес. Опитай отново по-късно.", "ip-throttle");

        switch (_formTokens.Check(proof.FormToken))
        {
            case FormTokenStatus.Invalid:
                return new(StatusCodes.Status400BadRequest, GenericFailure, "form-token-invalid");
            case FormTokenStatus.SubmittedTooFast:
                return new(StatusCodes.Status400BadRequest,
                    "Формата е изпратена твърде бързо. Изчакай няколко секунди и опитай отново.", "too-fast");
            case FormTokenStatus.Expired:
                return new(StatusCodes.Status400BadRequest,
                    "Формата е отворена твърде дълго. Опресни страницата и опитай отново.", "form-expired");
        }

        if (!await _humanVerifier.VerifyAsync(proof.TurnstileToken, ip, ct))
            return new(StatusCodes.Status400BadRequest,
                "Не успяхме да потвърдим, че не си робот. Опитай отново.", "turnstile");

        return null;
    }

    public void RecordRegistration(string ip) => _throttle.RecordRegistration(ip);
}

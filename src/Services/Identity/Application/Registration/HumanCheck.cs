namespace Svara.Identity.Application.Registration;

/// <summary>What every form behind an <see cref="IHumanVerifier"/> check shares.</summary>
public static class HumanCheck
{
    /// <summary>The hidden field the Turnstile widget adds to the Razor form it is rendered in.</summary>
    public const string FormFieldName = "cf-turnstile-response";

    public const string FailedMessage = "Не успяхме да потвърдим, че не си робот. Опитай отново.";
}

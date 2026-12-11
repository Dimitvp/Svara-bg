namespace Svara.Identity.Application;

public sealed class AvatarValidationException : Exception
{
    public AvatarValidationException(string message) : base(message) { }
}

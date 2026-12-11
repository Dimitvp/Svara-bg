namespace Svara.Identity.Application;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host        { get; init; } = string.Empty;
    public int    Port        { get; init; } = 587;
    public string Username    { get; init; } = string.Empty;
    public string Password    { get; init; } = string.Empty;
    public string FromAddress { get; init; } = "system@svara.bg";
    public string FromName    { get; init; } = "Свара.bg";
}

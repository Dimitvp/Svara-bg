namespace Svara.Identity.Application;

/// <summary>
/// House bot accounts (section "Bots"). The names are public configuration; the client secret
/// and the shared bot password are secrets that come from the environment
/// (<c>Bots__ClientSecret</c>, <c>Bots__Password</c>). Without both, no bot account or bots client
/// exists and bots are simply off.
/// </summary>
public sealed class BotAccountsOptions
{
    public const string SectionName = "Bots";

    /// <summary>The OpenIddict client Svara.Bots signs in with (password grant, bot accounts only).</summary>
    public const string ClientId = "svara-bots";

    public string? ClientSecret { get; set; }
    public string? Password     { get; set; }

    /// <summary>Balance a newly created bot account starts with.</summary>
    public decimal StartingChips { get; set; } = 100_000m;

    /// <summary>Usernames of the bot accounts (ASCII, like every Identity username).</summary>
    public List<string> Accounts { get; set; } = [];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(Password) && Accounts.Count > 0;
}

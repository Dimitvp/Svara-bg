namespace Svara.Frontend.E2E;

/// <summary>
/// Central place for base URLs, credentials and shared timeouts. Override via environment:
///   E2E_BASE_URL        (default: http://localhost:4200)
///   E2E_IDENTITY_URL    (default: http://localhost:5001 — where the browser reaches Identity)
///   E2E_ADMIN_EMAIL     full (non-guest) account — needed for kibik grid view and table creation
///   E2E_ADMIN_PASSWORD
///   E2E_GAME_URL        (default: http://localhost:5002 — the Game service's own port)
///   E2E_GAME_INTERNAL_KEY  Game:InternalApiKey of the local stack — needed for the Svarka test hook
/// Tests that need a full account are skipped (Assert.Ignore) when the credentials aren't set.
/// </summary>
internal static class PlaywrightSettings
{
    public static string BaseUrl =>
        Environment.GetEnvironmentVariable("E2E_BASE_URL") ?? "http://localhost:4200";

    public static string IdentityUrl =>
        (Environment.GetEnvironmentVariable("E2E_IDENTITY_URL") ?? "http://localhost:5001").TrimEnd('/');

    public static string? AdminEmail    => Environment.GetEnvironmentVariable("E2E_ADMIN_EMAIL");
    public static string? AdminPassword => Environment.GetEnvironmentVariable("E2E_ADMIN_PASSWORD");

    public static string GameUrl =>
        (Environment.GetEnvironmentVariable("E2E_GAME_URL") ?? "http://localhost:5002").TrimEnd('/');

    public static string? GameInternalKey => Environment.GetEnvironmentVariable("E2E_GAME_INTERNAL_KEY");

    public const int DefaultTimeoutMs = 10_000;
}

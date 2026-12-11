using System.Security.Claims;

namespace Svara.Shared.Infrastructure.Security;

/// <summary>
/// Shared helpers for reading the identity claims that every service depends on,
/// so the "sub" lookup and the display-name fallback chain live in one place.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns the OAuth subject ("sub") claim, or null when absent.</summary>
    public static string? GetSubjectId(this ClaimsPrincipal? user)
        => user?.FindFirst("sub")?.Value;

    /// <summary>
    /// Returns the caller's display name, trying "name", then the classic name claim,
    /// then "preferred_username", falling back to <paramref name="fallback"/>.
    /// </summary>
    public static string GetDisplayName(this ClaimsPrincipal? user, string fallback)
        => user?.FindFirst("name")?.Value
        ?? user?.FindFirst(ClaimTypes.Name)?.Value
        ?? user?.FindFirst("preferred_username")?.Value
        ?? fallback;

    /// <summary>True only for tokens issued by the guest grant — never set for real accounts.</summary>
    public static bool IsGuest(this ClaimsPrincipal? user)
        => user?.HasClaim(GuestClaim, "true") ?? false;

    /// <summary>True only for tokens issued to a house bot account through the bots client.</summary>
    public static bool IsBot(this ClaimsPrincipal? user)
        => user?.HasClaim(BotClaim, "true") ?? false;

    public const string GuestClaim = "is_guest";
    public const string BotClaim   = "is_bot";
}

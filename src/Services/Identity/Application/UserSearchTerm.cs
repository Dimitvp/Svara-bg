namespace Svara.Identity.Application;

/// <summary>Rules for the player-search term (GET users/search).</summary>
public static class UserSearchTerm
{
    public const int MinLength = 2;

    /// <summary>No username is longer, so a longer term could only be a costly scan that finds nothing.</summary>
    public const int MaxLength = 32;

    /// <summary>Returns the Bulgarian error to show, or null when the term is acceptable.</summary>
    public static string? Validate(string? term)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Length < MinLength)
            return $"Минимум {MinLength} символа.";
        if (term.Length > MaxLength)
            return $"Максимум {MaxLength} символа.";
        return null;
    }
}

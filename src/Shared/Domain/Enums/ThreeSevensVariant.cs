namespace Svara.Shared.Domain.Enums;

/// <summary>
/// Table-level rule variant that controls how three sevens are scored.
/// Set by the table creator — cannot change mid-session.
/// </summary>
public enum ThreeSevensVariant
{
    /// <summary>Variant A — Three Sevens score 34 pts and beat everything including Three Aces.</summary>
    SevensBeat = 0,

    /// <summary>Variant B — Three Sevens score 32.5 pts. Three Aces (33 pts) are stronger.</summary>
    AcesBeat = 1,

    /// <summary>Variant C — Standard scoring. Three Sevens score 21 pts (7 x 3).</summary>
    Standard = 2
}

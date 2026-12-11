namespace Svara.Game.Application.Services;

/// <summary>Outcome of an atomic chip debit attempt against Identity — never an exception.</summary>
public enum ChipDebitResult
{
    Success,
    /// <summary>Identity reported the player's balance was too low (HTTP 409).</summary>
    InsufficientBalance,
    /// <summary>Network failure, timeout, or any non-2xx/409 response.</summary>
    Unavailable,
}

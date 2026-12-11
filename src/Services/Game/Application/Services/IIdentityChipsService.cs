using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface IIdentityChipsService
{
    /// <summary>
    /// Credits the player's stored chip balance by <paramref name="delta"/> (e.g. on leave/refund).
    /// <paramref name="delta"/> must be positive — debits go through <see cref="TryDebitAsync"/>.
    /// Never throws for an expected outcome: a missing player and an Identity failure are reported
    /// via the returned <see cref="ChipCreditResult"/>.
    /// </summary>
    Task<ChipCreditResult> AddChipsAsync(PlayerId playerId, decimal delta, CancellationToken ct = default);

    /// <summary>Returns the player's current stored chip balance, or null if unreachable.</summary>
    Task<decimal?> GetChipsAsync(PlayerId playerId, CancellationToken ct = default);

    /// <summary>
    /// Atomically debits <paramref name="amount"/> from the player's stored chip balance — the
    /// buy-in path. Never throws for an expected outcome (insufficient balance, Identity
    /// unreachable); those are reported via the returned <see cref="ChipDebitResult"/>.
    /// </summary>
    Task<ChipDebitResult> TryDebitAsync(PlayerId playerId, decimal amount, string reason, CancellationToken ct = default);
}

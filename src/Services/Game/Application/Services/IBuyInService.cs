using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public enum BuyInOutcome
{
    Success,
    /// <summary>Redis session lock rejected — the player is already seated at a different table.</summary>
    AlreadyAtAnotherTable,
    InsufficientBalance,
    ChipsServiceUnavailable,
    /// <summary>Table.Join threw (table full, banned, below minimum buy-in, etc.) after a successful debit.</summary>
    DomainRejected,
}

public sealed record BuyInResult(BuyInOutcome Outcome, string? DomainErrorMessage = null)
{
    public bool Success => Outcome == BuyInOutcome.Success;
}

/// <summary>
/// Owns the full buy-in sequence — session lock, atomic chip debit, seating, and compensation on
/// any failure — so every hub method that seats a player for chips (JoinTable, kibik auto-join,
/// kibik admin-approve) goes through one place instead of duplicating the lock/debit/refund dance.
/// </summary>
public interface IBuyInService
{
    /// <summary>
    /// Order: acquire the one-table-at-a-time session lock, atomically debit the buy-in from the
    /// player's Identity balance, then seat them at <paramref name="table"/>. If seating fails
    /// after a successful debit, the debit is refunded and the session lock released before
    /// returning. The seat is never created unless the debit succeeded first.
    /// </summary>
    /// <param name="ct">
    /// Accepted but deliberately never forwarded to the debit, seat, refund, or lock-release
    /// steps — once the session lock is held, that sequence always runs to completion so a
    /// dropped caller (e.g. a SignalR disconnect mid-call) can never leave a player
    /// debited-but-unseated or seated-but-never-debited.
    /// </param>
    Task<BuyInResult> BuyInAsync(
        Table table,
        PlayerId playerId,
        decimal chips,
        string displayName,
        string? avatarUrl,
        int? avatarOffsetX,
        int? avatarOffsetY,
        int? avatarZoom,
        bool isBot,
        string reason,
        CancellationToken ct = default);
}

using Svara.Identity.Application.Dtos;

namespace Svara.Identity.Application.Services;

/// <summary>
/// Player account administration: listing, banning, and chip adjustment. Shared by
/// <c>AdminController</c> (OpenIddict-role-gated, for future direct admin sessions against
/// Identity) and the internal-key-gated endpoints the separate Svara.Admin service calls, so the
/// two access paths can never drift on business rules like "deductions never go below zero".
/// </summary>
public interface IAdminOperationsService
{
    Task<PagedResult<AdminUserEntry>> ListUsersAsync(
        int page, int size, string? search, CancellationToken ct);

    Task<AdminUserDetail?> GetUserAsync(string userId, CancellationToken ct);

    /// <summary>
    /// Bans the player, records why (see <c>PlayerModerationEvent</c>), and best-effort notifies
    /// them via a system chat message — the reason is never optional, since a ban with no
    /// explanation anywhere is exactly the gap this was built to close.
    /// </summary>
    Task<AdminActionResult> BanUserAsync(string userId, int? durationDays, string reason, CancellationToken ct);

    Task<AdminActionResult> UnbanUserAsync(string userId, string reason, CancellationToken ct);

    /// <summary>Records <paramref name="reason"/> on the ChipReplenishment row itself (not just the
    /// caller's own audit trail) and best-effort notifies the player via a system chat message.</summary>
    Task<AdminActionResult> AdjustChipsAsync(string userId, decimal delta, string reason, CancellationToken ct);
}

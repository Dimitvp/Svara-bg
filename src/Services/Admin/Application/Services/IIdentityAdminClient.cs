using Svara.Admin.Application.Dtos;

namespace Svara.Admin.Application.Services;

public enum PlayerActionResult
{
    Success,
    NotFound,
    InvalidInput,
}

/// <summary>
/// Calls Identity's internal, X-Internal-Key-gated player administration endpoints
/// (<c>AdminInternalController</c>). Player accounts live entirely in Identity; Svara.Admin never
/// touches that database directly, only through this service-to-service contract.
/// </summary>
public interface IIdentityAdminClient
{
    Task<PagedResult<PlayerEntry>> ListPlayersAsync(int page, int size, string? search, CancellationToken ct);
    Task<PlayerDetail?> GetPlayerAsync(string userId, CancellationToken ct);
    Task<PlayerActionResult> BanUserAsync(string userId, int? durationDays, string reason, CancellationToken ct);
    Task<PlayerActionResult> UnbanUserAsync(string userId, string reason, CancellationToken ct);
    Task<PlayerActionResult> AdjustChipsAsync(string userId, decimal delta, string reason, CancellationToken ct);
}

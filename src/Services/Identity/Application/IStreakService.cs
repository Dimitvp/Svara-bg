using Svara.Identity.Application.Dtos;

namespace Svara.Identity.Application;

public interface IStreakService
{
    /// <summary>Current streak state for the player — never mutates anything.</summary>
    Task<StreakStatus> GetStatusAsync(string userId, CancellationToken ct);

    /// <summary>Claims today's streak bonus if eligible (a round played today, not already
    /// claimed today). Grants nothing but still advances the streak day when the player's
    /// balance is already at or above <see cref="ReplenishmentPolicy.StreakBalanceCap"/>.</summary>
    Task<StreakClaimResult> ClaimAsync(string userId, CancellationToken ct);
}

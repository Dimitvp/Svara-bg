using Svara.Identity.Domain;

namespace Svara.Identity.Data;

/// <summary>
/// Audit record of a ban/unban action against a player, mirroring ChipReplenishment's role for
/// chip changes. Before this existed, a ban had no reason, no history, and no per-player surface
/// at all — the player simply found themselves locked out with no explanation anywhere.
/// </summary>
public sealed class PlayerModerationEvent
{
    public Guid     Id           { get; private set; }
    public string   UserId       { get; private set; } = null!;
    public PlayerModerationAction Action { get; private set; }
    public string   Reason       { get; private set; } = null!;

    /// <summary>Set only for <see cref="PlayerModerationAction.Banned"/>; null means permanent.</summary>
    public DateTimeOffset? LockoutEnd { get; private set; }

    public DateTime OccurredAt   { get; private set; }

    private PlayerModerationEvent() { }

    public static PlayerModerationEvent Create(
        string userId,
        PlayerModerationAction action,
        string reason,
        DateTimeOffset? lockoutEnd,
        DateTime occurredAt)
        => new()
        {
            Id         = Guid.NewGuid(),
            UserId     = userId,
            Action     = action,
            Reason     = reason,
            LockoutEnd = lockoutEnd,
            OccurredAt = occurredAt,
        };
}

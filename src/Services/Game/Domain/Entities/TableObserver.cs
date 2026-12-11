using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Entities;

public sealed class TableObserver
{
    public PlayerId PlayerId    { get; }
    public DateTimeOffset JoinedAt { get; } = DateTimeOffset.UtcNow;
    public string   DisplayName { get; }
    public string?  AvatarUrl   { get; }
    /// <summary>
    /// True when the admin has explicitly approved this observer (required for private tables).
    /// Auto-approved for public and house tables.
    /// </summary>
    public bool IsApproved { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    public TableObserver(PlayerId playerId, string displayName, string? avatarUrl, bool isApproved = false)
    {
        PlayerId    = playerId;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Кибик" : displayName;
        AvatarUrl   = avatarUrl;
        IsApproved  = isApproved;
        ApprovedAt  = isApproved ? DateTimeOffset.UtcNow : null;
    }

    public void Approve()
    {
        IsApproved = true;
        ApprovedAt = DateTimeOffset.UtcNow;
    }
}

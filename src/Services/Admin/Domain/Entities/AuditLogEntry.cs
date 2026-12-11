namespace Svara.Admin.Domain.Entities;

/// <summary>
/// An immutable record of one admin action. Written for every admin operation (not only sensitive
/// ones) so "who did what to whom, and why" is always reconstructable, required for a real-money-
/// adjacent platform even while the site is free to play.
/// </summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; private set; }
    public Guid ActorAdminUserId { get; private set; }
    public string Action { get; private set; } = null!;
    public string? TargetType { get; private set; }
    public string? TargetId { get; private set; }
    public string? Reason { get; private set; }
    public string? MetadataJson { get; private set; }
    public string? IpAddress { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private AuditLogEntry() { } // EF Core

    public static AuditLogEntry Create(
        Guid actorAdminUserId,
        string action,
        string? targetType,
        string? targetId,
        string? reason,
        string? metadataJson,
        string? ipAddress) => new()
    {
        Id               = Guid.NewGuid(),
        ActorAdminUserId = actorAdminUserId,
        Action           = action,
        TargetType       = targetType,
        TargetId         = targetId,
        Reason           = reason,
        MetadataJson     = metadataJson,
        IpAddress        = ipAddress,
        OccurredAt       = DateTimeOffset.UtcNow,
    };
}

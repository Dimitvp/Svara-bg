using Svara.Admin.Domain.Enums;

namespace Svara.Admin.Domain.Entities;

/// <summary>
/// A pending high-impact admin action awaiting a second admin's approval (four-eyes principle).
/// The requesting admin cannot approve their own request: enforced here, not just in the UI, so
/// the rule holds even if both admin accounts belong to the same person, as they currently do.
/// </summary>
public sealed class DualControlRequest
{
    public Guid Id { get; private set; }
    public Guid RequestedByAdminUserId { get; private set; }
    public SensitiveActionType ActionType { get; private set; }
    public string PayloadJson { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public DualControlStatus Status { get; private set; }
    public Guid? ResolvedByAdminUserId { get; private set; }
    public string? ResolutionNote { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    private DualControlRequest() { } // EF Core

    public static DualControlRequest Create(
        Guid requestedByAdminUserId,
        SensitiveActionType actionType,
        string payloadJson,
        string reason,
        TimeSpan validFor) => new()
    {
        Id                     = Guid.NewGuid(),
        RequestedByAdminUserId = requestedByAdminUserId,
        ActionType             = actionType,
        PayloadJson            = payloadJson,
        Reason                 = reason,
        Status                 = DualControlStatus.Pending,
        CreatedAt              = DateTimeOffset.UtcNow,
        ExpiresAt              = DateTimeOffset.UtcNow.Add(validFor),
    };

    public void Approve(Guid approverAdminUserId, DateTimeOffset now)
    {
        if (approverAdminUserId == RequestedByAdminUserId)
            throw new InvalidOperationException("Заявителят не може сам да одобри собствената си заявка.");

        EnsurePending(now);
        Status                 = DualControlStatus.Approved;
        ResolvedByAdminUserId  = approverAdminUserId;
        ResolvedAt             = now;
    }

    public void Reject(Guid approverAdminUserId, string note, DateTimeOffset now)
    {
        EnsurePending(now);
        Status                = DualControlStatus.Rejected;
        ResolvedByAdminUserId = approverAdminUserId;
        ResolutionNote        = note;
        ResolvedAt            = now;
    }

    private void EnsurePending(DateTimeOffset now)
    {
        if (Status != DualControlStatus.Pending)
            throw new InvalidOperationException($"Заявката вече е разгледана (статус: {Status}).");

        if (now > ExpiresAt)
        {
            Status = DualControlStatus.Expired;
            throw new InvalidOperationException("Заявката е изтекла и трябва да се подаде наново.");
        }
    }
}

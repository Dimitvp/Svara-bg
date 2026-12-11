namespace Svara.Admin.Application.Dtos;

public sealed record AuditLogEntryDto(
    Guid Id,
    Guid ActorAdminUserId,
    string Action,
    string? TargetType,
    string? TargetId,
    string? Reason,
    DateTimeOffset OccurredAt);

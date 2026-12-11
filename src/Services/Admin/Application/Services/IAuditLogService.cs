using Svara.Admin.Application.Dtos;

namespace Svara.Admin.Application.Services;

public interface IAuditLogService
{
    Task RecordAsync(
        Guid actorAdminUserId,
        string action,
        string? targetType,
        string? targetId,
        string? reason,
        string? metadataJson,
        string? ipAddress,
        CancellationToken ct);

    Task<List<AuditLogEntryDto>> QueryAsync(
        Guid? actorAdminUserId, string? targetId, int page, int size, CancellationToken ct);
}

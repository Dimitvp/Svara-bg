using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Repositories;

public interface IAuditLogRepository
{
    Task AddAsync(AuditLogEntry entry, CancellationToken ct);

    Task<List<AuditLogEntry>> QueryAsync(
        Guid? actorAdminUserId, string? targetId, int page, int size, CancellationToken ct);
}

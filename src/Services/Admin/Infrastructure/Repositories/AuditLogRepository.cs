using Microsoft.EntityFrameworkCore;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Infrastructure.Data;

namespace Svara.Admin.Infrastructure.Repositories;

public sealed class AuditLogRepository : IAuditLogRepository
{
    private readonly AdminDbContext _db;

    public AuditLogRepository(AdminDbContext db) => _db = db;

    public async Task AddAsync(AuditLogEntry entry, CancellationToken ct)
    {
        _db.AuditLogEntries.Add(entry);
        await _db.SaveChangesAsync(ct);
    }

    public Task<List<AuditLogEntry>> QueryAsync(
        Guid? actorAdminUserId, string? targetId, int page, int size, CancellationToken ct)
    {
        var query = _db.AuditLogEntries.AsQueryable();

        if (actorAdminUserId.HasValue)
            query = query.Where(e => e.ActorAdminUserId == actorAdminUserId.Value);
        if (!string.IsNullOrEmpty(targetId))
            query = query.Where(e => e.TargetId == targetId);

        return query
            .OrderByDescending(e => e.OccurredAt)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);
    }
}

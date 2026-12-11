using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Services;

public sealed class AuditLogService : IAuditLogService
{
    private readonly IAuditLogRepository _repository;

    public AuditLogService(IAuditLogRepository repository) => _repository = repository;

    public async Task RecordAsync(
        Guid actorAdminUserId,
        string action,
        string? targetType,
        string? targetId,
        string? reason,
        string? metadataJson,
        string? ipAddress,
        CancellationToken ct)
    {
        var entry = AuditLogEntry.Create(actorAdminUserId, action, targetType, targetId, reason, metadataJson, ipAddress);
        await _repository.AddAsync(entry, ct);
    }

    public async Task<List<AuditLogEntryDto>> QueryAsync(
        Guid? actorAdminUserId, string? targetId, int page, int size, CancellationToken ct)
    {
        var entries = await _repository.QueryAsync(actorAdminUserId, targetId, page, size, ct);
        return [.. entries.Select(e => new AuditLogEntryDto(
            e.Id, e.ActorAdminUserId, e.Action, e.TargetType, e.TargetId, e.Reason, e.OccurredAt))];
    }
}

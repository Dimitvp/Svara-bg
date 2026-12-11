using Microsoft.EntityFrameworkCore;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Domain.Enums;
using Svara.Admin.Infrastructure.Data;

namespace Svara.Admin.Infrastructure.Repositories;

public sealed class DualControlRequestRepository : IDualControlRequestRepository
{
    private readonly AdminDbContext _db;

    public DualControlRequestRepository(AdminDbContext db) => _db = db;

    public Task<DualControlRequest?> FindByIdAsync(Guid id, CancellationToken ct) =>
        _db.DualControlRequests.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<List<DualControlRequest>> ListPendingAsync(CancellationToken ct) =>
        _db.DualControlRequests
            .Where(d => d.Status == DualControlStatus.Pending)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);

    public Task AddAsync(DualControlRequest request, CancellationToken ct)
    {
        _db.DualControlRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}

using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Repositories;

public interface IDualControlRequestRepository
{
    Task<DualControlRequest?> FindByIdAsync(Guid id, CancellationToken ct);
    Task<List<DualControlRequest>> ListPendingAsync(CancellationToken ct);
    Task AddAsync(DualControlRequest request, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}

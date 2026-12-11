using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Repositories;

public interface IAdminUserRepository
{
    Task<AdminUser?> FindByIdAsync(Guid id, CancellationToken ct);
    Task<AdminUser?> FindByEmailAsync(string email, CancellationToken ct);
    Task<List<AdminUser>> ListActiveAsync(CancellationToken ct);
    Task AddAsync(AdminUser adminUser, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}

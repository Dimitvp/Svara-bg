using Microsoft.EntityFrameworkCore;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Infrastructure.Data;

namespace Svara.Admin.Infrastructure.Repositories;

public sealed class AdminUserRepository : IAdminUserRepository
{
    private readonly AdminDbContext _db;

    public AdminUserRepository(AdminDbContext db) => _db = db;

    public Task<AdminUser?> FindByIdAsync(Guid id, CancellationToken ct) =>
        _db.AdminUsers.FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<AdminUser?> FindByEmailAsync(string email, CancellationToken ct) =>
        _db.AdminUsers.FirstOrDefaultAsync(a => a.Email == email, ct);

    public Task<List<AdminUser>> ListActiveAsync(CancellationToken ct) =>
        _db.AdminUsers.Where(a => a.IsActive).ToListAsync(ct);

    public Task AddAsync(AdminUser adminUser, CancellationToken ct)
    {
        _db.AdminUsers.Add(adminUser);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}

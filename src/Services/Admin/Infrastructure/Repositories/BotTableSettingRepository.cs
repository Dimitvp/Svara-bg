using Microsoft.EntityFrameworkCore;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Infrastructure.Data;

namespace Svara.Admin.Infrastructure.Repositories;

public sealed class BotTableSettingRepository(AdminDbContext db) : IBotTableSettingRepository
{
    public Task<List<BotTableSetting>> ListAsync(CancellationToken ct) =>
        db.BotTableSettings.OrderBy(b => b.TableName).ToListAsync(ct);

    public Task<BotTableSetting?> FindAsync(string tableName, CancellationToken ct) =>
        db.BotTableSettings.FirstOrDefaultAsync(b => b.TableName == tableName, ct);

    public void Add(BotTableSetting setting) => db.BotTableSettings.Add(setting);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

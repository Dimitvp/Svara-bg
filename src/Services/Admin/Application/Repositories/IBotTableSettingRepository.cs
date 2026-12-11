using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Repositories;

public interface IBotTableSettingRepository
{
    Task<List<BotTableSetting>> ListAsync(CancellationToken ct);
    Task<BotTableSetting?> FindAsync(string tableName, CancellationToken ct);
    void Add(BotTableSetting setting);
    Task SaveChangesAsync(CancellationToken ct);
}

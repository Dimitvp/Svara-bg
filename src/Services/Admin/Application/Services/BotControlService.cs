using System.Text.Json;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Application.Services;

/// <summary>Lets admins turn the house bots down or off per table, and keeps Svara.Bots in step.</summary>
public interface IBotControlService
{
    /// <summary>
    /// Svara.Bots reports its tables and gets back how many bots each may seat. Tables it reports
    /// for the first time appear in the panel with their full capacity allowed.
    /// </summary>
    Task<BotSyncResponse> SyncAsync(BotSyncRequest request, CancellationToken ct);

    Task<List<BotTableSettingDto>> ListAsync(CancellationToken ct);

    Task SetLimitAsync(Guid adminId, SetBotLimitBody body, CancellationToken ct);
}

public sealed class BotControlService(
    IBotTableSettingRepository settings,
    IAuditLogService auditLog,
    TimeProvider time) : IBotControlService
{
    public async Task<BotSyncResponse> SyncAsync(BotSyncRequest request, CancellationToken ct)
    {
        var now   = time.GetUtcNow();
        var known = (await settings.ListAsync(ct)).ToDictionary(s => s.TableName, StringComparer.Ordinal);

        foreach (var report in request.Tables.DistinctBy(t => t.TableName))
        {
            if (!known.TryGetValue(report.TableName, out var setting))
            {
                setting = BotTableSetting.FirstSeen(report.TableName, report.Capacity);
                settings.Add(setting);
                known[report.TableName] = setting;
            }
            setting.Report(report.Capacity, report.HumansSeated, report.BotsSeated, now);
        }
        await settings.SaveChangesAsync(ct);

        return new BotSyncResponse(request.Tables
            .Select(t => new BotTableLimit(t.TableName, known[t.TableName].MaxBots))
            .DistinctBy(l => l.TableName)
            .ToList());
    }

    public async Task<List<BotTableSettingDto>> ListAsync(CancellationToken ct) =>
        (await settings.ListAsync(ct)).Select(s => new BotTableSettingDto(
            s.TableName, s.Capacity, s.MaxBots, s.HumansSeated, s.BotsSeated, s.LastReportAt, s.LimitChangedAt))
        .ToList();

    public async Task SetLimitAsync(Guid adminId, SetBotLimitBody body, CancellationToken ct)
    {
        var setting = await settings.FindAsync(body.TableName, ct) ?? throw new BotTableNotFoundException();
        var before  = setting.MaxBots;

        setting.SetLimit(body.MaxBots, adminId, time.GetUtcNow());
        await settings.SaveChangesAsync(ct);

        await auditLog.RecordAsync(
            adminId, "SetBotLimit", "BotTable", body.TableName, reason: null,
            metadataJson: JsonSerializer.Serialize(new { from = before, to = body.MaxBots }), ipAddress: null, ct);
    }
}

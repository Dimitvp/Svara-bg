using Microsoft.EntityFrameworkCore;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;

namespace Svara.Chat.Infrastructure.Repositories;

public sealed class ReportRepository : IReportRepository
{
    private readonly ChatDbContext _db;

    public ReportRepository(ChatDbContext db) => _db = db;

    public async Task SaveAsync(MessageReport report, CancellationToken ct = default)
    {
        await _db.MessageReports.AddAsync(report, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<MessageReport>> GetPendingAsync(CancellationToken ct = default)
        => await _db.MessageReports
            .Where(r => !r.IsReviewed)
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(ct);

    public async Task<bool> MarkReviewedAsync(Guid reportId, CancellationToken ct = default)
    {
        var report = await _db.MessageReports.FindAsync([reportId], ct);
        if (report is null) return false;

        report.MarkAsReviewed();
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public Task<bool> ExistsAsync(string reporterId, Guid messageId, CancellationToken ct = default)
        => _db.MessageReports.AnyAsync(
            r => r.ReporterId == reporterId && r.MessageId == messageId, ct);
}

using Svara.Chat.Domain;

namespace Svara.Chat.Application.Repositories;

public interface IReportRepository
{
    Task SaveAsync(MessageReport report, CancellationToken ct = default);
    Task<IReadOnlyList<MessageReport>> GetPendingAsync(CancellationToken ct = default);
    Task<bool> MarkReviewedAsync(Guid reportId, CancellationToken ct = default);
    Task<bool> ExistsAsync(string reporterId, Guid messageId, CancellationToken ct = default);
}

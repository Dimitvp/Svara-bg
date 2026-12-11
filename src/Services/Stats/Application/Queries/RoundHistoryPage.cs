namespace Svara.Stats.Application.Queries;

public record RoundHistoryPage(IReadOnlyList<RoundHistoryEntry> Items, string? NextCursor);

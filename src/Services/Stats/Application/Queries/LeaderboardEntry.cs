namespace Svara.Stats.Application.Queries;

public record LeaderboardEntry(
    int Rank,
    Guid PlayerId,
    string DisplayName,
    decimal NetChips,
    int TotalRounds,
    int TotalWins);

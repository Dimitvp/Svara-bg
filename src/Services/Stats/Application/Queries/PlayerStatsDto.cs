namespace Svara.Stats.Application.Queries;

public record PlayerStatsDto(
    Guid PlayerId,
    string DisplayName,
    int TotalRounds,
    int TotalWins,
    int TotalFolds,
    int TotalLightBets,
    int TotalSvarkas,
    decimal TotalChipsIn,
    decimal TotalChipsOut,
    decimal NetChips,
    string? BestCombination,
    DateTimeOffset? LastPlayedAt);

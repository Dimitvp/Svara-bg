namespace Svara.Stats.Application.Queries;

internal record PlayerSnapshotDto(
    string  DisplayName,
    decimal NetChips,
    int     TotalWins,
    int     TotalRounds);

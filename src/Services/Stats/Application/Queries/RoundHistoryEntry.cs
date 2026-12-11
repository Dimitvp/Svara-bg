namespace Svara.Stats.Application.Queries;

public record RoundHistoryEntry(
    Guid RoundId,
    Guid TableId,
    DateTimeOffset OccurredAt,
    decimal PotSize,
    bool WasSvarka,
    decimal ChipsIn,
    decimal ChipsOut,
    decimal NetChips,
    bool Folded,
    bool WentLight,
    string? Combination);

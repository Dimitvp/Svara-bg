namespace Svara.Stats.Application.Queries;

public record VariantStatsEntry(
    string ThreeSevensVariant,
    bool TwoSevensEnabled,
    int RoundsPlayed,
    int RoundsWon,
    int RoundsFolded,
    int RoundsSvarka,
    decimal ChipsIn,
    decimal ChipsOut,
    decimal NetChips);

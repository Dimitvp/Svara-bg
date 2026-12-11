namespace Svara.Game.Application.Dtos;

public record RoundHistoryEntryDto(
    int     RoundIndex,
    string  WinnerName,
    string  Combination,
    decimal Pot,
    double  Score);

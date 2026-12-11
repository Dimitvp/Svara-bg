using Svara.Game.Domain.Aggregates;

namespace Svara.Game.Application.Dtos;

public sealed record TableStateDto(
    string TableId,
    string Name,
    string CreatorId,
    string AdminId,
    string Phase,
    decimal Pot,
    int? DealerPosition,
    decimal AnteAmount,
    string ThreeSevensVariant,
    bool TwoSevensEnabled,
    int MaxBlindCircles,
    int MaxPlayers,
    decimal? MaxBuyIn,
    bool HasPassword,
    bool IsHouseTable,
    string CardRevealPolicy,
    IReadOnlyList<SeatDto> Seats,
    int HandsPlayed,
    IReadOnlyList<string> BannedPlayerIds,
    IReadOnlyList<RoundHistoryEntryDto> RoundHistory,
    string? CurrentActorId = null,
    IReadOnlyList<string>? SvarkaWinnerIds = null,
    bool AllowKibik = true,
    IReadOnlyList<ObserverDto>? Observers = null,
    LegalActionsDto? CurrentActorOptions = null)
{
    public static TableStateDto From(
        Table table,
        IReadOnlyList<RoundHistoryEntryDto>? roundHistory = null,
        IReadOnlyList<string>? svarkaWinnerIds = null)
    {
        var round   = table.CurrentRound;
        var actorId = round?.CurrentActorId;

        return new(
            table.Id.ToString(),
            table.Name,
            table.CreatorId.Value.ToString(),
            table.AdminId.Value.ToString(),
            round?.Phase.ToString() ?? "None",
            round?.Pot.Total ?? 0m,
            round?.DealerPosition,
            table.Rules.AnteAmount,
            table.Rules.ThreeSevensVariant.ToString(),
            table.Rules.TwoSevensEnabled,
            table.Rules.MaxBlindCircles,
            table.Rules.MaxPlayers,
            table.Rules.MaxBuyIn,
            table.Password is not null,
            table.IsHouseTable,
            table.Rules.CardRevealPolicy.ToString(),
            table.Seats.Select(SeatDto.From).ToList(),
            table.HandsPlayed,
            table.BannedPlayerIds.Select(id => id.Value.ToString()).ToList(),
            roundHistory ?? [],
            actorId?.Value.ToString(),
            svarkaWinnerIds,
            table.Rules.AllowKibik,
            table.Observers.Select(ObserverDto.From).ToList(),
            actorId is { } id ? LegalActionsDto.From(round!.GetLegalActions(id)) : null);
    }
}

using Svara.Game.Domain.Aggregates;

namespace Svara.Game.Application.Dtos;

public sealed record TableSummaryDto(
    string   TableId,
    string   Name,
    string   CreatorId,
    string   CreatorName,
    string   AdminId,
    string   AdminName,
    int      SeatsOccupied,
    int      SeatsTotal,
    decimal  AnteAmount,
    decimal? MaxBuyIn,
    bool     HasPassword,
    bool     IsHouseTable,
    string   ThreeSevensVariant,
    bool     TwoSevensEnabled,
    string   Phase,
    bool     AllowKibik,
    // House bots among the seated (Svara.Bots makes room for people by this count: humans = SeatsOccupied - BotsSeated).
    int      BotsSeated,
    IReadOnlyList<TableSummaryPlayerDto> Players)
{
    public static TableSummaryDto From(Table table)
    {
        // One snapshot, so the counts always match the listed players.
        var seats     = table.Seats;
        var adminSeat = seats.FirstOrDefault(s => s.PlayerId == table.AdminId);
        var adminName = adminSeat?.DisplayName ?? table.CreatorName;
        return new(
            table.Id.Value.ToString(),
            table.Name,
            table.CreatorId.Value.ToString(),
            table.CreatorName,
            table.AdminId.Value.ToString(),
            adminName,
            seats.Count,
            table.Rules.MaxPlayers,
            table.Rules.AnteAmount,
            table.Rules.MaxBuyIn,
            table.Password is not null,
            table.IsHouseTable,
            table.Rules.ThreeSevensVariant.ToString(),
            table.Rules.TwoSevensEnabled,
            table.CurrentRound?.Phase.ToString() ?? "Waiting",
            table.Rules.AllowKibik,
            seats.Count(s => s.IsBot),
            seats.Select(TableSummaryPlayerDto.From).ToList());
    }
}

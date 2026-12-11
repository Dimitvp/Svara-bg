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
    int      BotsSeated)
{
    public static TableSummaryDto From(Table table)
    {
        var adminSeat = table.Seats.FirstOrDefault(s => s.PlayerId == table.AdminId);
        var adminName = adminSeat?.DisplayName ?? table.CreatorName;
        return new(
            table.Id.Value.ToString(),
            table.Name,
            table.CreatorId.Value.ToString(),
            table.CreatorName,
            table.AdminId.Value.ToString(),
            adminName,
            table.Seats.Count,
            table.Rules.MaxPlayers,
            table.Rules.AnteAmount,
            table.Rules.MaxBuyIn,
            table.Password is not null,
            table.IsHouseTable,
            table.Rules.ThreeSevensVariant.ToString(),
            table.Rules.TwoSevensEnabled,
            table.CurrentRound?.Phase.ToString() ?? "Waiting",
            table.Rules.AllowKibik,
            table.Seats.Count(s => s.IsBot));
    }
}

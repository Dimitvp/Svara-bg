using Svara.Game.Domain.Aggregates;

namespace Svara.Game.Application.Dtos;

public sealed record TableDiscoverDto(
    string   TableId,
    string   Name,
    string   AdminName,
    bool     IsHouseTable,
    decimal  AnteAmount,
    int      FreeSeats,
    int      TotalSeats,
    decimal? LastPotWon,
    decimal? BiggestPotToday,
    IReadOnlyList<TablePlayerEntry> Players)
{
    public static TableDiscoverDto From(Table table)
    {
        var adminSeat = table.Seats.FirstOrDefault(s => s.PlayerId == table.AdminId);
        var adminName = adminSeat?.DisplayName ?? table.CreatorName;

        return new TableDiscoverDto(
            TableId:         table.Id.Value.ToString(),
            Name:            table.Name,
            AdminName:       adminName,
            IsHouseTable:    table.IsHouseTable,
            AnteAmount:      table.Rules.AnteAmount,
            FreeSeats:       table.Rules.MaxPlayers - table.Seats.Count,
            TotalSeats:      table.Rules.MaxPlayers,
            LastPotWon:      table.LastPotWon,
            BiggestPotToday: table.BiggestPotToday,
            Players:         table.Seats.Select(s => new TablePlayerEntry(s.PlayerId.Value.ToString(), s.DisplayName, s.IsBot)).ToList());
    }
}

public sealed record TablePlayerEntry(string PlayerId, string DisplayName, bool IsBot);

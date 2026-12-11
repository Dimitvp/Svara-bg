using Microsoft.AspNetCore.SignalR;
using Svara.Game.Application.Dtos;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;

namespace Svara.Game.Application.Services;

public sealed class TableBroadcaster(
    ITableManager tables,
    ITurnTimeoutService turnTimeout,
    IHubContext<Hubs.GameHub> hubContext) : ITableBroadcaster
{
    public async Task BroadcastStateAsync(Table table, IReadOnlyList<string>? svarkaWinnerIds = null, CancellationToken ct = default)
    {
        var state = TableStateDto.From(table, tables.GetRoundHistory(table.Id), svarkaWinnerIds);
        await hubContext.Clients.Group(table.Id.Value.ToString()).SendAsync("TableUpdated", state, ct);
        turnTimeout.Sync(table);
    }

    public async Task SendHandsAsync(IEnumerable<Seat> seats, CancellationToken ct = default)
    {
        foreach (var seat in seats)
        {
            if (seat.Hand is null) continue;
            var connectionId = tables.GetConnectionForPlayer(seat.PlayerId);
            if (connectionId is null) continue;
            await hubContext.Clients.Client(connectionId).SendAsync("HandDealt", seat.Hand.Select(CardDto.From).ToList(), ct);
        }
    }
}

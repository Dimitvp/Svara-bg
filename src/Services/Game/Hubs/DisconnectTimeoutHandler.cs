using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Hubs;

public sealed class DisconnectTimeoutHandler(
    ITableManager tables,
    ISeatRemovalService seatRemoval,
    IStartVoteService startVotes) : IDisconnectTimeoutHandler
{
    public async Task HandleTimeoutAsync(PlayerId playerId, TableId tableId)
    {
        var table = tables.FindTable(tableId);
        if (table is null) return;

        await seatRemoval.RemoveDisconnectedAsync(table, playerId);
        await startVotes.PlayerLeftAsync(table, playerId);
    }
}

using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface IDisconnectTimeoutHandler
{
    Task HandleTimeoutAsync(PlayerId playerId, TableId tableId);
}

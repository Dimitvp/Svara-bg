using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface IDisconnectGracePeriodService
{
    void StartGracePeriod(PlayerId playerId, TableId tableId, int seconds = GameLimits.DisconnectGracePeriodSeconds);
    void CancelGracePeriod(PlayerId playerId);

    /// <summary>True while a disconnect grace-period timer is still counting down for this player.</summary>
    bool IsActive(PlayerId playerId);
}

using Svara.Game.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface ITurnTimeoutHandler
{
    /// <summary>
    /// Applies the default action (skip blind / fold) for a player who did not act within
    /// <see cref="GameLimits.TurnActionTimeoutSeconds"/>. A no-op if the round has already
    /// moved on — the actor acted, or something else changed the phase — since the timer that
    /// fired is then stale.
    /// </summary>
    Task HandleTimeoutAsync(TableId tableId, PlayerId actorId, RoundPhase phase);
}

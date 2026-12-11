using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Server-side backstop for a Svarka: nothing but a tied player's click continues one, and a tied
/// player who never clicks (idle, gone, a bot) would leave the table in Svarka forever. After
/// <see cref="GameLimits.SvarkaAutoContinueSeconds"/> the Svarka is continued exactly as if a tied
/// player had pressed "Продължи сварката".
/// </summary>
public interface ISvarkaTimeoutService
{
    /// <summary>Starts the clock for the table's current Svarka (a no-op if it is not in Svarka).</summary>
    void Arm(Table table);

    /// <summary>Stops the table's clock — its Svarka was continued, or the round or table ended.</summary>
    void Cancel(TableId tableId);
}

using Svara.Game.Domain.ValueObjects;

namespace Svara.Game.Application.Dtos;

/// <summary>
/// What the current actor may do and for how much. The amounts are public (everyone sees the
/// bets on the table), so this goes to the whole table group.
/// </summary>
public sealed record LegalActionsDto(
    bool    CanBlind,
    decimal MinBlind,
    decimal MaxBlind,
    bool    CanEndBlind,
    bool    CanFold,
    bool    CanCall,
    decimal CallAmount,
    bool    CanRaise,
    decimal MinRaise,
    decimal MaxRaise,
    bool    CanDeclareLight)
{
    public static LegalActionsDto From(LegalActions actions) => new(
        actions.CanBlind, actions.MinBlind, actions.MaxBlind, actions.CanEndBlind,
        actions.CanFold, actions.CanCall, actions.CallAmount,
        actions.CanRaise, actions.MinRaise, actions.MaxRaise,
        actions.CanDeclareLight);
}

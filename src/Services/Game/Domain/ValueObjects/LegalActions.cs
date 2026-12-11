namespace Svara.Game.Domain.ValueObjects;

/// <summary>
/// What the player whose turn it is may do right now, with the exact amounts the round accepts.
/// Built only by <see cref="Aggregates.Round.GetLegalActions"/>, from the same rules its betting
/// methods enforce, so a client (the browser HUD or a bot) never has to recompute them.
/// </summary>
/// <param name="CanBlind">A blind bet between <paramref name="MinBlind"/> and <paramref name="MaxBlind"/> is accepted.</param>
/// <param name="CanEndBlind">The player may end blind betting ("Без сляпо").</param>
/// <param name="CanFold">Fold; with <paramref name="CallAmount"/> 0 it is a check and the player stays in.</param>
/// <param name="CanCall">Call <paramref name="CallAmount"/>; with 0 it is a check.</param>
/// <param name="CanRaise">A raise that puts in between <paramref name="MinRaise"/> and <paramref name="MaxRaise"/> is accepted.</param>
/// <param name="CanDeclareLight">Светло: the player cannot cover <paramref name="CallAmount"/> and may go all-in with cards shown.</param>
public sealed record LegalActions(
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
    /// <summary>Not this player's turn, or not a phase in which a player acts.</summary>
    public static readonly LegalActions None = new(
        CanBlind: false, MinBlind: 0m, MaxBlind: 0m, CanEndBlind: false,
        CanFold: false, CanCall: false, CallAmount: 0m,
        CanRaise: false, MinRaise: 0m, MaxRaise: 0m, CanDeclareLight: false);

    internal static LegalActions ForBlindBet(decimal minBlind, decimal chips) => None with
    {
        CanBlind    = chips >= minBlind,
        MinBlind    = minBlind,
        MaxBlind    = chips,
        CanEndBlind = true,
    };

    internal static LegalActions ForBetting(decimal callAmount, decimal minRaise, decimal chips, bool lightAllowed) => None with
    {
        CanFold         = true,
        CanCall         = chips >= callAmount,
        CallAmount      = callAmount,
        CanRaise        = chips >= minRaise,
        MinRaise        = minRaise,
        MaxRaise        = chips,
        CanDeclareLight = lightAllowed && chips > 0m && chips < callAmount,
    };
}

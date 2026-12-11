namespace Svara.Game.Domain.Enums;

public enum RoundPhase
{
    Ante,
    Dealing,
    BlindBet,
    NormalBet,
    LightBet,  // a player has declared светло — all-in, hand revealed
    Showdown,
    Svarka,
    Complete
}

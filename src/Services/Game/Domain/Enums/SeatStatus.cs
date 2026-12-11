namespace Svara.Game.Domain.Enums;

public enum SeatStatus
{
    Waiting,       // at the table but not yet in current round
    Active,        // in the current round, has not folded
    Light,         // all-in with hand revealed (светло) — still participates in showdown
    Folded,        // folded this round
    Out,           // eliminated — no chips remaining
    Disconnected   // lost connection mid-round; grace period, has not folded yet
}

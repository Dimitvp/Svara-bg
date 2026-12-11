namespace Svara.Identity.Application;

/// <summary>
/// Single source of truth for all chip replenishment business rules.
/// No magic numbers anywhere else — always reference these constants.
/// </summary>
public static class ReplenishmentPolicy
{
    public const decimal StartingBalance        = 1_000m;
    public const decimal BalanceCap             = 3_000m;  // no replenishment at or above this
    public const decimal DailyRecoveryTarget    = 200m;    // bring low/empty balance up to this
    public const decimal DailyRecoveryThreshold = 50m;     // trigger daily if balance < this
    public const int     DailyCooldownHours     = 20;      // minimum hours between daily grants
    public const decimal WeeklyBonusStandard    = 500m;    // retired — kept so old records keep meaning
    public const decimal WeeklyBonusActive      = 750m;    // retired — kept so old records keep meaning
    public const int     WeeklyActiveRoundMin   = 10;      // retired — kept so old records keep meaning

    /// <summary>Separate, higher cap for the streak bonus — deliberately above <see cref="BalanceCap"/>
    /// so a player who is topped off by daily recovery still has room for the streak ladder.</summary>
    public const decimal StreakBalanceCap = 5_000m;

    /// <summary>IANA id for the local day boundary the streak uses — the whole audience is in
    /// Bulgaria, and a UTC boundary would cut a Bulgarian evening session in half.</summary>
    public const string StreakTimeZone = "Europe/Sofia";

    /// <summary>Bonus chips for streak day N (1-indexed) — index 0 is day 1, index 6 (day 7) repeats.</summary>
    public static readonly IReadOnlyList<decimal> StreakLadder = [100m, 150m, 200m, 300m, 400m, 500m, 750m];

    public static decimal StreakAmountForDay(int day) => StreakLadder[day - 1];
}

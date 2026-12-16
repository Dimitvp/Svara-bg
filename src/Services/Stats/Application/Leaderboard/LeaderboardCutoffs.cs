namespace Svara.Stats.Application.Leaderboard;

/// <summary>
/// Works out the instant from which the daily and weekly leaderboards count rounds.
/// </summary>
/// <remarks>
/// "Today" is the Bulgarian calendar day (Europe/Sofia), the same day boundary the Identity
/// service's daily streak uses. The whole audience is in Bulgaria, and a UTC boundary would
/// reset the daily leaderboard at 02:00 (03:00 in summer) local time, in the middle of an
/// evening session.
/// </remarks>
public sealed class LeaderboardCutoffs
{
    /// <summary>IANA id of the time zone that defines a player's "today".</summary>
    public const string PlayersTimeZoneId = "Europe/Sofia";

    /// <summary>The weekly leaderboard is a rolling window, not a calendar week.</summary>
    public static readonly TimeSpan WeeklyWindow = TimeSpan.FromDays(7);

    private static readonly TimeZoneInfo PlayersTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(PlayersTimeZoneId);

    private readonly TimeProvider _time;

    public LeaderboardCutoffs(TimeProvider time) => _time = time;

    /// <summary>Midnight at the start of the current Bulgarian day, as a UTC instant.</summary>
    public DateTimeOffset StartOfToday()
    {
        var localNow      = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), PlayersTimeZone);
        var localMidnight = localNow.Date; // Kind.Unspecified: read as PlayersTimeZone below
        var utcMidnight   = TimeZoneInfo.ConvertTimeToUtc(localMidnight, PlayersTimeZone);

        // Npgsql only writes a DateTimeOffset with a zero offset into a timestamptz column.
        return new DateTimeOffset(utcMidnight, TimeSpan.Zero);
    }

    /// <summary>The start of the rolling seven-day window that ends now.</summary>
    public DateTimeOffset StartOfWeek() => _time.GetUtcNow() - WeeklyWindow;
}

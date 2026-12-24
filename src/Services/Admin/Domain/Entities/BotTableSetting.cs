using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Domain.Entities;

/// <summary>
/// One table the bots (Svara.Bots) keep alive, as the admin panel sees and controls it.
/// Svara.Bots reports the table every few seconds (how many bots it has for it, who sits there);
/// admins set <see cref="MaxBots"/>, the most bots allowed there — 0 turns the table's bots off.
/// </summary>
public sealed class BotTableSetting
{
    public string TableName { get; private set; } = null!;

    /// <summary>Bot accounts Svara.Bots has for this table (its configuration).</summary>
    public int Capacity { get; private set; }

    /// <summary>The admins' limit, 0..<see cref="Capacity"/>. Starts at the capacity.</summary>
    public int MaxBots { get; private set; }

    public int HumansSeated { get; private set; }
    public int BotsSeated   { get; private set; }
    public DateTimeOffset LastReportAt { get; private set; }

    public Guid?           LimitChangedBy { get; private set; }
    public DateTimeOffset? LimitChangedAt { get; private set; }

    private BotTableSetting() { } // EF

    /// <summary>A table Svara.Bots reports for the first time: all its bots allowed. Follow with <see cref="Report"/>.</summary>
    public static BotTableSetting FirstSeen(string tableName, int capacity) =>
        new() { TableName = tableName, Capacity = Math.Max(0, capacity), MaxBots = Math.Max(0, capacity) };

    /// <summary>
    /// Svara.Bots' latest view of the table. A smaller capacity lowers the limit with it; a larger
    /// one raises it only where all bots were allowed, so a limit an admin lowered stays.
    /// </summary>
    public void Report(int capacity, int humansSeated, int botsSeated, DateTimeOffset now)
    {
        var allAllowed = MaxBots == Capacity && Capacity > 0;
        Capacity     = Math.Max(0, capacity);
        MaxBots      = allAllowed ? Capacity : Math.Min(MaxBots, Capacity);
        HumansSeated = Math.Max(0, humansSeated);
        BotsSeated   = Math.Max(0, botsSeated);
        LastReportAt = now;
    }

    public void SetLimit(int maxBots, Guid adminId, DateTimeOffset now)
    {
        if (maxBots < 0 || maxBots > Capacity)
            throw new InvalidBotLimitException(Capacity);

        MaxBots        = maxBots;
        LimitChangedBy = adminId;
        LimitChangedAt = now;
    }
}

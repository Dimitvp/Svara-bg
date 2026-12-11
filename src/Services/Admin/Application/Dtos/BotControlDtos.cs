namespace Svara.Admin.Application.Dtos;

/// <summary>Svara.Bots' report for one of its tables (internal sync).</summary>
public sealed record BotTableReport(string TableName, int Capacity, int HumansSeated, int BotsSeated);

public sealed record BotSyncRequest(IReadOnlyList<BotTableReport> Tables);

/// <summary>The limit Svara.Bots must respect for a table.</summary>
public sealed record BotTableLimit(string TableName, int MaxBots);

public sealed record BotSyncResponse(IReadOnlyList<BotTableLimit> Tables);

/// <summary>One table as the admin panel shows it.</summary>
public sealed record BotTableSettingDto(
    string TableName,
    int Capacity,
    int MaxBots,
    int HumansSeated,
    int BotsSeated,
    DateTimeOffset LastReportAt,
    DateTimeOffset? LimitChangedAt);

public sealed record SetBotLimitBody(string TableName, int MaxBots);

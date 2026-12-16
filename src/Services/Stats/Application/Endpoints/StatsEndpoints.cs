using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Svara.Stats.Application.Leaderboard;
using Svara.Stats.Application.Queries;
using Svara.Stats.Infrastructure.Data;

namespace Svara.Stats.Application.Endpoints;

internal static class StatsEndpoints
{
    internal static WebApplication MapStats(this WebApplication app)
    {
        var group = app.MapGroup("/").RequireAuthorization();

        group.MapGet("/leaderboard",                        GetLeaderboard);
        group.MapGet("/players/{id:guid}/stats",            GetPlayerStats);
        group.MapGet("/players/{id:guid}/history",          GetPlayerHistory);
        group.MapGet("/players/{id:guid}/stats/by-variant", GetVariantStats);

        // Service-to-service endpoints — no user JWT; gated by the shared X-Internal-Key header.
        var internalGroup = app.MapGroup("/api/internal")
            .AddEndpointFilter<InternalApiKeyEndpointFilter>();
        internalGroup.MapGet("/players/{id:guid}/rounds-count", GetRoundsCount);
        internalGroup.MapGet("/players/{id:guid}/snapshot",     GetPlayerSnapshot);

        return app;
    }

    private static async Task<IResult> GetLeaderboard(
        StatsDbContext db,
        LeaderboardCutoffs cutoffs,
        [FromQuery] string period = "alltime",
        [FromQuery] int limit     = 50,
        CancellationToken ct      = default)
    {
        if (period is not ("alltime" or "weekly" or "daily"))
            return Results.BadRequest("period must be alltime, weekly, or daily.");

        limit = Math.Clamp(limit, 1, 200);

        if (period == "alltime")
        {
            var rows = await db.PlayerStats
                .OrderByDescending(p => p.NetChips)
                .Take(limit)
                .Select(p => new { p.PlayerId, p.DisplayName, p.NetChips, p.TotalRounds, p.TotalWins })
                .ToListAsync(ct);

            return Results.Ok(rows.Select((r, i) =>
                new LeaderboardEntry(i + 1, r.PlayerId, r.DisplayName, r.NetChips, r.TotalRounds, r.TotalWins)));
        }

        var cutoff = period == "daily"
            ? cutoffs.StartOfToday()
            : cutoffs.StartOfWeek();

        // Aggregate chip totals from RoundParticipant joined to RoundRecord for the period.
        // Grouping by both PlayerId and DisplayName avoids a second lookup (1:1 relationship).
        var periodRows = await db.RoundParticipants
            .Where(rp => rp.Round.OccurredAt >= cutoff)
            .GroupBy(rp => new { rp.PlayerId, rp.Player.DisplayName })
            .Select(g => new
            {
                g.Key.PlayerId,
                g.Key.DisplayName,
                NetChips    = g.Sum(rp => rp.NetChips),
                TotalRounds = g.Count(),
                TotalWins   = g.Count(rp => rp.NetChips > 0),
            })
            .OrderByDescending(x => x.NetChips)
            .Take(limit)
            .ToListAsync(ct);

        return Results.Ok(periodRows.Select((r, i) =>
            new LeaderboardEntry(i + 1, r.PlayerId, r.DisplayName, r.NetChips, r.TotalRounds, r.TotalWins)));
    }

    private static async Task<IResult> GetPlayerStats(
        Guid id,
        StatsDbContext db,
        CancellationToken ct)
    {
        var stats = await db.PlayerStats.FindAsync([id], ct);
        if (stats is null) return Results.NotFound();

        return Results.Ok(new PlayerStatsDto(
            stats.PlayerId,
            stats.DisplayName,
            stats.TotalRounds,
            stats.TotalWins,
            stats.TotalFolds,
            stats.TotalLightBets,
            stats.TotalSvarkas,
            stats.TotalChipsIn,
            stats.TotalChipsOut,
            stats.NetChips,
            stats.BestCombination?.ToString(),
            stats.LastPlayedAt));
    }

    private static async Task<IResult> GetPlayerHistory(
        Guid id,
        StatsDbContext db,
        [FromQuery] string? cursor = null,
        [FromQuery] int limit      = 20,
        CancellationToken ct       = default)
    {
        limit = Math.Clamp(limit, 1, 100);

        var q = db.RoundParticipants.Where(rp => rp.PlayerId == id);

        if (cursor is not null)
        {
            if (!TryDecodeCursor(cursor, out var cursorAt, out var cursorId))
                return Results.BadRequest("Invalid cursor.");

            q = q.Where(rp =>
                rp.Round.OccurredAt < cursorAt ||
                (rp.Round.OccurredAt == cursorAt && rp.RoundId < cursorId));
        }

        var items = await q
            .Include(rp => rp.Round)
            .OrderByDescending(rp => rp.Round.OccurredAt)
            .ThenByDescending(rp => rp.RoundId)
            .Take(limit + 1)
            .ToListAsync(ct);

        var hasMore = items.Count > limit;
        if (hasMore) items.RemoveAt(items.Count - 1);

        var nextCursor = hasMore
            ? EncodeCursor(items[^1].Round.OccurredAt, items[^1].RoundId)
            : null;

        return Results.Ok(new RoundHistoryPage(
            items.Select(rp => new RoundHistoryEntry(
                rp.RoundId,
                rp.Round.TableId,
                rp.Round.OccurredAt,
                rp.Round.PotSize,
                rp.Round.WasSvarka,
                rp.ChipsIn,
                rp.ChipsOut,
                rp.NetChips,
                rp.Folded,
                rp.WentLight,
                rp.Combination?.ToString())).ToList(),
            nextCursor));
    }

    private static async Task<IResult> GetVariantStats(
        Guid id,
        StatsDbContext db,
        CancellationToken ct)
    {
        var rows = await db.RoundParticipants
            .Where(rp => rp.PlayerId == id)
            .GroupBy(rp => new
            {
                rp.Round.ThreeSevensVariant,
                rp.Round.TwoSevensEnabled,
            })
            .Select(g => new
            {
                g.Key.ThreeSevensVariant,
                g.Key.TwoSevensEnabled,
                RoundsPlayed = g.Count(),
                RoundsWon    = g.Count(rp => rp.NetChips > 0),
                RoundsFolded = g.Count(rp => rp.Folded),
                RoundsSvarka = g.Count(rp => rp.Round.WasSvarka),
                ChipsIn      = g.Sum(rp => rp.ChipsIn),
                ChipsOut     = g.Sum(rp => rp.ChipsOut),
                NetChips     = g.Sum(rp => rp.NetChips),
            })
            .OrderBy(r => r.ThreeSevensVariant)
            .ThenBy(r => r.TwoSevensEnabled)
            .ToListAsync(ct);

        return Results.Ok(rows.Select(r => new VariantStatsEntry(
            r.ThreeSevensVariant.ToString(),
            r.TwoSevensEnabled,
            r.RoundsPlayed,
            r.RoundsWon,
            r.RoundsFolded,
            r.RoundsSvarka,
            r.ChipsIn,
            r.ChipsOut,
            r.NetChips)));
    }

    private static async Task<IResult> GetPlayerSnapshot(
        Guid id,
        StatsDbContext db,
        CancellationToken ct)
    {
        var stats = await db.PlayerStats.FindAsync([id], ct);
        if (stats is null) return Results.NotFound();

        return Results.Ok(new PlayerSnapshotDto(
            stats.DisplayName,
            stats.NetChips,
            stats.TotalWins,
            stats.TotalRounds));
    }

    private static async Task<IResult> GetRoundsCount(
        Guid id,
        StatsDbContext db,
        [FromQuery] DateTimeOffset since,
        CancellationToken ct)
    {
        var count = await db.RoundParticipants
            .CountAsync(rp => rp.PlayerId == id && rp.Round.OccurredAt >= since, ct);
        return Results.Ok(count);
    }

    private static string EncodeCursor(DateTimeOffset at, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{at.Ticks}_{id}"));

    private static bool TryDecodeCursor(string cursor, out DateTimeOffset at, out Guid id)
    {
        at = default;
        id = default;
        try
        {
            var raw   = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = raw.Split('_', 2);
            if (parts.Length != 2) return false;
            if (!long.TryParse(parts[0], out var ticks)) return false;
            if (!Guid.TryParse(parts[1], out id)) return false;
            at = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;

namespace Svara.Game.Application.Services;

/// <summary>How a player's time at a table ended.</summary>
public enum SeatEndReason { Left, Kicked, Banned, Disconnected, Abandoned }

/// <summary>
/// Records how long a person sat at a table, how many hands they played and who was there when
/// they sat down. It answers whether people stay longer at tables the house bots keep alive
/// (Grafana dashboard "Ботове и задържане", from these log lines in Loki). Bots are not recorded.
/// </summary>
public interface ISeatSessionRecorder
{
    void SeatEnded(Table table, Seat seat, SeatEndReason reason);
}

public sealed class SeatSessionRecorder(TimeProvider time, ILogger<SeatSessionRecorder> logger) : ISeatSessionRecorder
{
    public void SeatEnded(Table table, Seat seat, SeatEndReason reason)
    {
        if (seat.IsBot) return;

        var seconds = (int)Math.Max(0, (time.GetUtcNow() - seat.JoinedAt).TotalSeconds);
        logger.LogInformation(
            "Seat session ended: {PlayerId} at {TableName} after {Seconds} s, {HandsPlayed} hand(s); " +
            "sat down with {Company} ({BotsAtJoin} bot(s), {PeopleAtJoin} other player(s)); {EndedBy}. House table: {IsHouseTable}",
            seat.PlayerId.Value, table.Name, seconds, seat.HandsPlayed,
            seat.CompanyAtJoin.Kind, seat.CompanyAtJoin.Bots, seat.CompanyAtJoin.People,
            reason.ToString().ToLowerInvariant(), table.IsHouseTable);
    }
}

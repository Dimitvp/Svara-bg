using Svara.Game.Application.Services;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;

namespace Svara.Game.Tests;

public sealed class SpySeatSessionRecorder : ISeatSessionRecorder
{
    private readonly List<(PlayerId PlayerId, SeatEndReason Reason)> _ended = [];
    private readonly object _lock = new();

    public IReadOnlyList<(PlayerId PlayerId, SeatEndReason Reason)> Ended { get { lock (_lock) return _ended.ToList(); } }

    public void SeatEnded(Table table, Seat seat, SeatEndReason reason)
    {
        lock (_lock) _ended.Add((seat.PlayerId, reason));
    }
}

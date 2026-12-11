using Svara.Game.Domain.Entities;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Services;

public sealed class ShowdownService : IShowdownService
{
    private readonly IHandScorer _scorer;

    public ShowdownService(IHandScorer scorer) => _scorer = scorer;

    public SvetloEvaluation EvaluateSvetlo(Seat svetloSeat, IReadOnlyList<Seat> otherSeats, TableRules rules)
    {
        var svetloScore = _scorer.Score(svetloSeat.Hand!, rules).Score;

        var beaters = new List<Seat>();
        var tied    = new List<Seat>();
        var losers  = new List<Seat>();

        foreach (var seat in otherSeats)
        {
            var score = _scorer.Score(seat.Hand!, rules).Score;
            if      (score > svetloScore)  beaters.Add(seat);
            else if (score == svetloScore) tied.Add(seat);
            else                           losers.Add(seat);
        }

        return new SvetloEvaluation(svetloScore, beaters, tied, losers);
    }

    public ShowdownResult Evaluate(IReadOnlyList<Seat> activeSeats, TableRules rules)
    {
        if (activeSeats.Count == 0)
            throw new ArgumentException("At least one active seat is required.", nameof(activeSeats));

        var scored = activeSeats
            .Select(seat => (Seat: seat, Hand: _scorer.Score(seat.Hand!, rules)))
            .ToList();

        var best    = scored.MaxBy(s => s.Hand)!.Hand;
        var winners = scored
            .Where(s => s.Hand.CompareTo(best) == 0)
            .Select(s => s.Seat.PlayerId)
            .ToList();

        return new ShowdownResult(winners, best);
    }
}

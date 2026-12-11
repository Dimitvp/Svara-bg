using Svara.Game.Domain.Entities;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Services;

public interface IShowdownService
{
    ShowdownResult Evaluate(IReadOnlyList<Seat> activeSeats, TableRules rules);

    /// <summary>
    /// Scores <paramref name="svetloSeat"/> and every seat in <paramref name="otherSeats"/> and
    /// classifies each challenger as a beater (score &gt; Svetlo), tied (score == Svetlo), or loser.
    /// </summary>
    SvetloEvaluation EvaluateSvetlo(Seat svetloSeat, IReadOnlyList<Seat> otherSeats, TableRules rules);
}

using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Services;

namespace Svara.Game.Tests;

/// <summary>
/// Wraps the real ShowdownService but can be configured to force a Svarka (tie) result
/// for the next Evaluate call, enabling ContinueSvarka integration tests.
/// </summary>
public sealed class SpyShowdownService(IHandScorer scorer) : IShowdownService
{
    private readonly ShowdownService _inner = new(scorer);
    private readonly object _lock = new();
    private IReadOnlyList<PlayerId>? _forcedWinners;
    private IReadOnlyList<PlayerId>? _forcedSvetloTied;
    private IReadOnlyList<PlayerId>? _forcedSvetloBeaters;

    /// <summary>Forces all active seats to tie on the next showdown.</summary>
    public void ForceNextAllTie()
    {
        lock (_lock) _forcedWinners = Array.Empty<PlayerId>();
    }

    /// <summary>Forces a single specific player to win on the next showdown (no Svarka).</summary>
    public void ForceNextWinner(PlayerId winner)
    {
        lock (_lock) _forcedWinners = new[] { winner };
    }

    /// <summary>Forces exactly two specific players to tie on the next showdown.</summary>
    public void ForceNextTieBetween(PlayerId p1, PlayerId p2)
    {
        lock (_lock) _forcedWinners = new[] { p1, p2 };
    }

    /// <summary>Forces the given players to tie with the Svetlo player on the next EvaluateSvetlo call.</summary>
    public void ForceNextSvetloTie(params PlayerId[] tiedWithSvetlo)
    {
        lock (_lock) _forcedSvetloTied = tiedWithSvetlo;
    }

    /// <summary>
    /// Forces the given players to beat the Svetlo player (everyone else among otherSeats loses)
    /// on the next EvaluateSvetlo call — enables deterministic NormalContinue/chained-auto-Svetlo
    /// tests without needing to control real dealt cards.
    /// </summary>
    public void ForceNextSvetloBeaters(params PlayerId[] beaters)
    {
        lock (_lock) _forcedSvetloBeaters = beaters;
    }

    public SvetloEvaluation EvaluateSvetlo(Seat svetloSeat, IReadOnlyList<Seat> otherSeats, TableRules rules)
    {
        IReadOnlyList<PlayerId>? forcedTied;
        IReadOnlyList<PlayerId>? forcedBeaters;
        lock (_lock)
        {
            forcedTied    = _forcedSvetloTied;
            _forcedSvetloTied = null;
            forcedBeaters = _forcedSvetloBeaters;
            _forcedSvetloBeaters = null;
        }

        if (forcedBeaters is not null)
        {
            var beaters = otherSeats.Where(s => forcedBeaters.Contains(s.PlayerId)).ToList();
            var losers  = otherSeats.Where(s => !forcedBeaters.Contains(s.PlayerId)).ToList();
            return new SvetloEvaluation(11m, beaters, Array.Empty<Seat>(), losers);
        }

        if (forcedTied is not null)
        {
            var tied   = otherSeats.Where(s => forcedTied.Contains(s.PlayerId)).ToList();
            var losers = otherSeats.Where(s => !forcedTied.Contains(s.PlayerId)).ToList();
            return new SvetloEvaluation(11m, Array.Empty<Seat>(), tied, losers);
        }

        return _inner.EvaluateSvetlo(svetloSeat, otherSeats, rules);
    }

    public ShowdownResult Evaluate(IReadOnlyList<Seat> activeSeats, TableRules rules)
    {
        IReadOnlyList<PlayerId>? forced;
        lock (_lock)
        {
            forced = _forcedWinners;
            _forcedWinners = null;
        }

        if (forced is not null)
        {
            var winners = forced.Count == 0
                ? (IReadOnlyList<PlayerId>)activeSeats.Select(s => s.PlayerId).ToList()
                : forced;
            return new ShowdownResult(winners, HandCombination.HighCard(Card.Of(Suit.Spades, Rank.Ace)));
        }

        return _inner.Evaluate(activeSeats, rules);
    }
}

using System.Collections.Concurrent;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure.TestHooks;

/// <summary>
/// Local end-to-end tests only (registered solely in Development with TestHooks:Enabled — see
/// Program.cs): real cards are random, so a browser test cannot otherwise reach a Svarka. After
/// <see cref="TieNextShowdownOf"/> the next showdown among exactly those players is a tie; every
/// other showdown is scored normally.
/// </summary>
public sealed class TestHookShowdownService(IShowdownService inner) : IShowdownService
{
    private readonly ConcurrentDictionary<string, byte> _armed = new();

    public void TieNextShowdownOf(IEnumerable<PlayerId> players) => _armed[Key(players)] = 0;

    public ShowdownResult Evaluate(IReadOnlyList<Seat> activeSeats, TableRules rules)
    {
        var players = activeSeats.Select(s => s.PlayerId).ToList();
        return players.Count > 1 && _armed.TryRemove(Key(players), out _)
            ? new ShowdownResult(players, HandCombination.HighCard(Card.Of(Suit.Clubs, Rank.Ace)))
            : inner.Evaluate(activeSeats, rules);
    }

    public SvetloEvaluation EvaluateSvetlo(Seat svetloSeat, IReadOnlyList<Seat> otherSeats, TableRules rules)
        => inner.EvaluateSvetlo(svetloSeat, otherSeats, rules);

    private static string Key(IEnumerable<PlayerId> players) =>
        string.Join(',', players.Select(p => p.Value).Order());
}

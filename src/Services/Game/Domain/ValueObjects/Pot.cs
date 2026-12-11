using System.Collections.Immutable;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.ValueObjects;

/// <summary>
/// The chips wagered in a hand, and who put them in. The per-player contributions survive a
/// Svarka carry-over (the pot is handed to the continuation round as is), which is what lets a
/// hand in progress be voided exactly — see <see cref="Aggregates.Table.StackAtHandStart"/>.
/// </summary>
public sealed record Pot
{
    private readonly ImmutableDictionary<PlayerId, decimal> _contributions;

    public decimal Total { get; }

    private Pot(decimal total, ImmutableDictionary<PlayerId, decimal> contributions)
    {
        Total          = total;
        _contributions = contributions;
    }

    public static Pot Empty() => new(0m, ImmutableDictionary<PlayerId, decimal>.Empty);

    public Pot Add(PlayerId playerId, decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумата трябва да е положителна.", nameof(amount));
        return new(Total + amount, _contributions.SetItem(playerId, ContributionOf(playerId) + amount));
    }

    /// <summary>Removes a refunded amount from the pot (e.g. voided blind bets). See <see cref="Add"/>.</summary>
    public Pot Subtract(PlayerId playerId, decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумата трябва да е положителна.", nameof(amount));
        var remaining = ContributionOf(playerId) - amount;
        if (remaining < 0)
            throw new InvalidOperationException("Не може да се върне повече, отколкото играчът е вложил.");
        return new(Total - amount,
            remaining == 0 ? _contributions.Remove(playerId) : _contributions.SetItem(playerId, remaining));
    }

    /// <summary>Every player's contribution (for a Svarka chain: since its first hand).</summary>
    public IReadOnlyDictionary<PlayerId, decimal> Contributions => _contributions;

    /// <summary>Everything the player has put into this pot (for a Svarka chain: since its first hand).</summary>
    public decimal ContributionOf(PlayerId playerId) => _contributions.GetValueOrDefault(playerId);

    public decimal SvarkaCost(int tiedPlayerCount)
    {
        if (tiedPlayerCount <= 0)
            throw new ArgumentException("Броят наравни играчи трябва да е положителен.", nameof(tiedPlayerCount));
        // Entry fee for joining a Svarka is always rounded DOWN in the joining player's favor.
        return Math.Floor(Total / tiedPlayerCount * 100) / 100;
    }

    public override string ToString() => $"{Total} chips";
}

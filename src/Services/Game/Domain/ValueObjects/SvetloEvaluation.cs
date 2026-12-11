using Svara.Game.Domain.Entities;

namespace Svara.Game.Domain.ValueObjects;

/// <summary>Result of evaluating every other active player's hand against the Svetlo player's score.</summary>
public sealed class SvetloEvaluation
{
    public decimal          SvetloScore { get; }
    public IReadOnlyList<Seat> Beaters  { get; }  // score > SvetloScore
    public IReadOnlyList<Seat> Tied     { get; }  // score == SvetloScore
    public IReadOnlyList<Seat> Losers   { get; }  // score < SvetloScore

    public SvetloEvaluation(
        decimal            svetloScore,
        IReadOnlyList<Seat> beaters,
        IReadOnlyList<Seat> tied,
        IReadOnlyList<Seat> losers)
    {
        SvetloScore = svetloScore;
        Beaters     = beaters;
        Tied        = tied;
        Losers      = losers;
    }
}

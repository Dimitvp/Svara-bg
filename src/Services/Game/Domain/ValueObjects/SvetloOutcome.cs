using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.ValueObjects;

public enum SvetloOutcomeType
{
    /// <summary>Case A — nobody beats Svetlo; pot goes to the Svetlo player.</summary>
    SvetloWins,
    /// <summary>Cases B1 / F(1 beater) — exactly one player beats Svetlo with no others; they win instantly.</summary>
    SingleWinner,
    /// <summary>Cases B2 / C / F(≥2 beaters) — Svetlo eliminated; multiple players continue in normal betting.</summary>
    NormalContinue,
    /// <summary>Cases D / E — Svetlo and challenger(s) are tied; new Svarka in Svetlo mode.</summary>
    Svarka,
}

public sealed class SvetloOutcome
{
    public SvetloOutcomeType       Type              { get; }
    public PlayerId                SvetloPlayerId    { get; }

    // SvetloWins: WinnerId == SvetloPlayerId
    // SingleWinner: WinnerId == the one beater
    public PlayerId?               WinnerId          { get; private init; }
    public decimal                 PotAmount         { get; private init; }

    // NormalContinue: players who continue betting
    public IReadOnlyList<PlayerId>? ContinuingPlayerIds { get; private init; }

    // Svarka: all tied participants (Svetlo + tied challengers)
    public IReadOnlyList<PlayerId>? SvarkaPlayerIds  { get; private init; }
    public decimal                  EntryFee         { get; private init; }

    private SvetloOutcome(SvetloOutcomeType type, PlayerId svetloPlayerId)
    {
        Type           = type;
        SvetloPlayerId = svetloPlayerId;
    }

    public static SvetloOutcome SvetloWins(PlayerId svetloPlayerId, decimal pot) =>
        new(SvetloOutcomeType.SvetloWins, svetloPlayerId)
        {
            WinnerId  = svetloPlayerId,
            PotAmount = pot,
        };

    public static SvetloOutcome SingleWinner(PlayerId winnerId, PlayerId svetloPlayerId, decimal pot) =>
        new(SvetloOutcomeType.SingleWinner, svetloPlayerId)
        {
            WinnerId  = winnerId,
            PotAmount = pot,
        };

    public static SvetloOutcome NormalContinue(
        IReadOnlyList<PlayerId> continuingPlayerIds,
        PlayerId svetloPlayerId) =>
        new(SvetloOutcomeType.NormalContinue, svetloPlayerId)
        {
            ContinuingPlayerIds = continuingPlayerIds,
        };

    public static SvetloOutcome Svarka(
        IReadOnlyList<PlayerId> svarkaPlayerIds,
        PlayerId svetloPlayerId,
        decimal pot,
        decimal entryFee) =>
        new(SvetloOutcomeType.Svarka, svetloPlayerId)
        {
            SvarkaPlayerIds = svarkaPlayerIds,
            PotAmount       = pot,
            EntryFee        = entryFee,
        };
}

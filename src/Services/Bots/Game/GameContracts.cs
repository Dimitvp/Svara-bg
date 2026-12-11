namespace Svara.Bots.Game;

// Client-side views of Game's wire DTOs — only the fields a bot reads. Unknown fields are ignored,
// so Game can add to its DTOs without breaking the bots.

internal sealed record TableSummary(
    string  TableId,
    string  Name,
    bool    IsHouseTable,
    decimal AnteAmount,
    int     SeatsOccupied,
    int     SeatsTotal,
    string  Phase,
    int     BotsSeated = 0)
{
    /// <summary>People seated at the table (disconnected ones in their grace period included).</summary>
    public int HumansSeated => SeatsOccupied - BotsSeated;
}

internal sealed record SeatView(
    string  PlayerId,
    string  DisplayName,
    decimal Chips,
    string  Status,
    bool    IsBot);

internal sealed record LegalActionsView(
    bool    CanBlind,
    decimal MinBlind,
    decimal MaxBlind,
    bool    CanEndBlind,
    bool    CanFold,
    bool    CanCall,
    decimal CallAmount,
    bool    CanRaise,
    decimal MinRaise,
    decimal MaxRaise,
    bool    CanDeclareLight);

internal sealed record TableStateView(
    string                  TableId,
    string                  Phase,
    decimal                 Pot,
    decimal                 AnteAmount,
    string                  ThreeSevensVariant,
    bool                    TwoSevensEnabled,
    IReadOnlyList<SeatView> Seats,
    string?                 CurrentActorId,
    LegalActionsView?       CurrentActorOptions,
    IReadOnlyList<string>?  SvarkaWinnerIds = null);

internal sealed record CardView(string Suit, string Rank);

internal sealed record RoundResultView(IReadOnlyList<string> WinnerNames, decimal Pot, string? WinnerCombination);

internal sealed record StartRoundRequestedView(string RequesterId, int TimeoutSeconds);

internal sealed record SvarkaJoinWindowView(decimal EntryFee, int TimeoutSeconds);

namespace Svara.Identity.Application.Dtos;

public sealed record StreakLadderEntry(int Day, decimal Amount);

public sealed record StreakStatus(
    int                            StreakDay,
    bool                           ClaimedToday,
    bool                           CanClaim,
    decimal                        NextAmount,
    IReadOnlyList<StreakLadderEntry> Ladder);

public sealed record StreakClaimResult(
    bool          Claimed,
    decimal       AmountGranted,
    string?       Reason,
    StreakStatus  Status);

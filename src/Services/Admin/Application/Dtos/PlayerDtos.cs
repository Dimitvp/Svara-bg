namespace Svara.Admin.Application.Dtos;

public sealed record PlayerEntry(
    string          Id,
    string          UserName,
    string          Email,
    decimal         Chips,
    bool            IsBanned,
    DateTimeOffset? LockoutEnd);

public sealed record PlayerReplenishmentEntry(
    Guid     Id,
    string   UserId,
    decimal  AmountAdded,
    decimal  BalanceBefore,
    decimal  BalanceAfter,
    string   Reason,
    DateTime TriggeredAt,
    string?  Note = null);

public sealed record PlayerDetail(
    string                                 Id,
    string                                 UserName,
    string                                 Email,
    decimal                                Chips,
    bool                                   IsBanned,
    DateTimeOffset?                        LockoutEnd,
    string[]                               Roles,
    List<PlayerReplenishmentEntry>         RecentReplenishments);

public sealed record PagedResult<T>(List<T> Items, int Total, int Page, int Size);

public sealed record RequestBanBody(int? DurationDays, string Reason);
public sealed record RequestUnbanBody(string Reason);
public sealed record AdjustChipsBody(decimal Delta, string Reason);

// Dual-control request payloads: serialized into DualControlRequest.PayloadJson when a sensitive
// player action is requested, and deserialized by IDualControlActionExecutor once approved.
public sealed record BanUserPayload(string UserId, int? DurationDays);
public sealed record UnbanUserPayload(string UserId);
public sealed record AdjustChipsPayload(string UserId, decimal Delta);

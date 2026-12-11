namespace Svara.Identity.Application.Dtos;

public sealed record AdminUserEntry(
    string          Id,
    string          UserName,
    string          Email,
    decimal         Chips,
    bool            IsBanned,
    DateTimeOffset? LockoutEnd);

public sealed record AdminUserDetail(
    string                          Id,
    string                          UserName,
    string                          Email,
    decimal                         Chips,
    bool                            IsBanned,
    DateTimeOffset?                 LockoutEnd,
    string[]                        Roles,
    List<ReplenishmentHistoryEntry> RecentReplenishments);

public sealed record ReplenishmentHistoryEntry(
    Guid     Id,
    string   UserId,
    decimal  AmountAdded,
    decimal  BalanceBefore,
    decimal  BalanceAfter,
    string   Reason,
    DateTime TriggeredAt,
    string?  Note = null);

public sealed record PagedResult<T>(List<T> Items, int Total, int Page, int Size);

/// <summary>Outcome of a write operation, shared between the MVC controller and the internal
/// service-to-service endpoints so both map it to the appropriate HTTP status the same way.</summary>
public enum AdminActionResult
{
    Success,
    UserNotFound,
    InvalidInput,
}

using Svara.Admin.Domain.Enums;

namespace Svara.Admin.Application.Dtos;

public sealed record CreateDualControlRequestBody(SensitiveActionType ActionType, string PayloadJson, string Reason);

public sealed record DualControlRequestDto(
    Guid Id,
    Guid RequestedByAdminUserId,
    SensitiveActionType ActionType,
    string PayloadJson,
    string Reason,
    DualControlStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public sealed record ResolveDualControlRequestBody(string? Note);

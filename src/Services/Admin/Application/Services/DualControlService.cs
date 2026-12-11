using System.Text.Json;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Domain.Entities;
using Svara.Admin.Domain.Enums;
using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Application.Services;

public sealed class DualControlService : IDualControlService
{
    private static readonly TimeSpan RequestValidity = TimeSpan.FromHours(24);

    private readonly IDualControlRequestRepository _requests;
    private readonly IAdminUserRepository          _adminUsers;
    private readonly IAuditLogService              _auditLog;
    private readonly IDualControlActionExecutor    _executor;
    private readonly IJwtTokenService              _tokens;
    private readonly TimeProvider                  _time;

    public DualControlService(
        IDualControlRequestRepository requests,
        IAdminUserRepository adminUsers,
        IAuditLogService auditLog,
        IDualControlActionExecutor executor,
        IJwtTokenService tokens,
        TimeProvider time)
    {
        _requests   = requests;
        _adminUsers = adminUsers;
        _auditLog   = auditLog;
        _executor   = executor;
        _tokens     = tokens;
        _time       = time;
    }

    public async Task<DualControlRequestDto> RequestAsync(
        Guid requestedByAdminUserId, CreateDualControlRequestBody body, CancellationToken ct)
    {
        var request = DualControlRequest.Create(
            requestedByAdminUserId, body.ActionType, body.PayloadJson, body.Reason, RequestValidity);

        await _requests.AddAsync(request, ct);
        await _requests.SaveChangesAsync(ct);

        await _auditLog.RecordAsync(
            requestedByAdminUserId, "DualControlRequested", nameof(DualControlRequest), request.Id.ToString(),
            body.Reason, body.PayloadJson, ipAddress: null, ct);

        return ToDto(request);
    }

    public async Task<List<DualControlRequestDto>> ListPendingAsync(CancellationToken ct) =>
        [.. (await _requests.ListPendingAsync(ct)).Select(ToDto)];

    public async Task<DualControlRequestDto> ApproveAsync(Guid requestId, Guid approverAdminUserId, CancellationToken ct)
    {
        var request = await _requests.FindByIdAsync(requestId, ct)
            ?? throw new DualControlRequestNotFoundException();

        request.Approve(approverAdminUserId, _time.GetUtcNow());

        // Execute before persisting the approval: if this throws (Identity unreachable, target
        // vanished, etc.), nothing below runs and the request stays Pending, not falsely Approved.
        await _executor.ExecuteAsync(request.ActionType, request.PayloadJson, request.Reason, ct);

        await _requests.SaveChangesAsync(ct);

        await _auditLog.RecordAsync(
            approverAdminUserId, "DualControlApproved", nameof(DualControlRequest), request.Id.ToString(),
            reason: null, metadataJson: null, ipAddress: null, ct);

        return ToDto(request);
    }

    public async Task<DualControlRequestDto> RejectAsync(
        Guid requestId, Guid approverAdminUserId, string? note, CancellationToken ct)
    {
        var request = await _requests.FindByIdAsync(requestId, ct)
            ?? throw new DualControlRequestNotFoundException();

        request.Reject(approverAdminUserId, note ?? string.Empty, _time.GetUtcNow());
        await _requests.SaveChangesAsync(ct);

        await _auditLog.RecordAsync(
            approverAdminUserId, "DualControlRejected", nameof(DualControlRequest), request.Id.ToString(),
            note, metadataJson: null, ipAddress: null, ct);

        return ToDto(request);
    }

    public async Task<PendingTotpResetResponse?> FindPendingTotpResetForAsync(string pendingToken, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);
        var pending = await _requests.ListPendingAsync(ct);

        var match = pending.FirstOrDefault(r =>
            r.ActionType == SensitiveActionType.ResetAdminTotp &&
            TryGetTargetAdminUserId(r.PayloadJson) == user.Id);

        if (match is null)
            return null;

        var requester = await _adminUsers.FindByIdAsync(match.RequestedByAdminUserId, ct);
        return new PendingTotpResetResponse(match.Id, requester?.DisplayName, match.Reason, match.CreatedAt);
    }

    public async Task ApproveTotpResetViaPendingTokenAsync(string pendingToken, Guid requestId, CancellationToken ct)
    {
        var user = await ResolvePendingUserAsync(pendingToken, ct);

        var request = await _requests.FindByIdAsync(requestId, ct)
            ?? throw new DualControlRequestNotFoundException();

        if (request.ActionType != SensitiveActionType.ResetAdminTotp ||
            TryGetTargetAdminUserId(request.PayloadJson) != user.Id)
            throw new DualControlRequestNotFoundException();

        request.Approve(user.Id, _time.GetUtcNow());

        // Same order as ApproveAsync: execute before persisting, so a failure leaves the request
        // Pending rather than falsely Approved.
        await _executor.ExecuteAsync(request.ActionType, request.PayloadJson, request.Reason, ct);

        await _requests.SaveChangesAsync(ct);

        await _auditLog.RecordAsync(
            user.Id, "DualControlApproved", nameof(DualControlRequest), request.Id.ToString(),
            reason: null, metadataJson: null, ipAddress: null, ct);
    }

    private async Task<AdminUser> ResolvePendingUserAsync(string pendingToken, CancellationToken ct)
    {
        var claims = _tokens.Validate(pendingToken);
        if (claims is not { Purpose: AdminTokenPurpose.MfaPending } valid)
            throw new InvalidPendingTokenException();

        return await _adminUsers.FindByIdAsync(valid.AdminUserId, ct)
            ?? throw new InvalidPendingTokenException();
    }

    private static Guid? TryGetTargetAdminUserId(string payloadJson)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<ResetAdminTotpPayload>(
                payloadJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return payload?.TargetAdminUserId;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DualControlRequestDto ToDto(DualControlRequest r) => new(
        r.Id, r.RequestedByAdminUserId, r.ActionType, r.PayloadJson, r.Reason, r.Status, r.CreatedAt, r.ExpiresAt);
}

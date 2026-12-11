using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Enums;

namespace Svara.Admin.Application.Endpoints;

/// <summary>
/// Player administration surfaced through Svara.Admin. Reads go straight through to Identity.
/// Ban/unban always go through dual control (per the site's four-eyes policy); chip adjustments
/// only need it above <see cref="DualControlChipThreshold"/>, matching the agreed threshold.
/// </summary>
internal static class PlayerManagementEndpoints
{
    private const decimal DualControlChipThreshold = 50_000m;

    internal static WebApplication MapPlayerManagement(this WebApplication app)
    {
        var group = app.MapGroup("/players").RequireAuthorization("AdminSession");

        group.MapGet("/", ListPlayers);
        group.MapGet("/{id}", GetPlayer);
        group.MapPost("/{id}/ban", RequestBan);
        group.MapPost("/{id}/unban", RequestUnban);
        group.MapPatch("/{id}/chips", AdjustChips);

        return app;
    }

    private static async Task<IResult> ListPlayers(
        IIdentityAdminClient identity,
        [FromQuery] int page,
        [FromQuery] int size,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        page = Math.Max(1, page == 0 ? 1 : page);
        size = Math.Clamp(size == 0 ? 20 : size, 1, 100);
        return Results.Ok(await identity.ListPlayersAsync(page, size, search, ct));
    }

    private static async Task<IResult> GetPlayer(string id, IIdentityAdminClient identity, CancellationToken ct)
    {
        var detail = await identity.GetPlayerAsync(id, ct);
        return detail is null ? Results.NotFound() : Results.Ok(detail);
    }

    private static async Task<IResult> RequestBan(
        string id, RequestBanBody body, HttpContext http, IDualControlService dualControl, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        var payloadJson = JsonSerializer.Serialize(new BanUserPayload(id, body.DurationDays));
        var request = await dualControl.RequestAsync(
            adminId, new CreateDualControlRequestBody(SensitiveActionType.BanUser, payloadJson, body.Reason), ct);
        return Results.Ok(request);
    }

    private static async Task<IResult> RequestUnban(
        string id, RequestUnbanBody body, HttpContext http, IDualControlService dualControl, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        var payloadJson = JsonSerializer.Serialize(new UnbanUserPayload(id));
        var request = await dualControl.RequestAsync(
            adminId, new CreateDualControlRequestBody(SensitiveActionType.UnbanUser, payloadJson, body.Reason), ct);
        return Results.Ok(request);
    }

    private static async Task<IResult> AdjustChips(
        string id,
        AdjustChipsBody body,
        HttpContext http,
        IIdentityAdminClient identity,
        IDualControlService dualControl,
        IAuditLogService auditLog,
        CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        if (Math.Abs(body.Delta) > DualControlChipThreshold)
        {
            var payloadJson = JsonSerializer.Serialize(new AdjustChipsPayload(id, body.Delta));
            var request = await dualControl.RequestAsync(
                adminId,
                new CreateDualControlRequestBody(SensitiveActionType.AdjustChipsAboveThreshold, payloadJson, body.Reason),
                ct);
            return Results.Ok(request);
        }

        var result = await identity.AdjustChipsAsync(id, body.Delta, body.Reason, ct);
        if (result == PlayerActionResult.NotFound) return Results.NotFound();
        if (result == PlayerActionResult.InvalidInput) return Results.BadRequest();

        await auditLog.RecordAsync(
            adminId, "AdjustChips", "Player", id, body.Reason,
            metadataJson: JsonSerializer.Serialize(new { body.Delta }), ipAddress: null, ct);

        return Results.NoContent();
    }
}

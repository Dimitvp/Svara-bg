using Microsoft.AspNetCore.Mvc;
using Svara.Admin.Application.Services;

namespace Svara.Admin.Application.Endpoints;

internal static class AuditLogEndpoints
{
    internal static WebApplication MapAuditLog(this WebApplication app)
    {
        app.MapGet("/audit-log", Query).RequireAuthorization("AdminSession");
        return app;
    }

    private static async Task<IResult> Query(
        IAuditLogService service,
        [FromQuery] Guid? actorAdminUserId,
        [FromQuery] string? targetId,
        [FromQuery] int page,
        [FromQuery] int size,
        CancellationToken ct)
    {
        page = Math.Max(1, page == 0 ? 1 : page);
        size = Math.Clamp(size == 0 ? 50 : size, 1, 200);

        return Results.Ok(await service.QueryAsync(actorAdminUserId, targetId, page, size, ct));
    }
}

using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Exceptions;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Admin.Application.Endpoints;

/// <summary>
/// House bots: admins see each bot table and set how many bots may sit there (0 = off); Svara.Bots
/// syncs over the internal endpoint every few seconds and follows the limits.
/// </summary>
internal static class BotControlEndpoints
{
    internal static WebApplication MapBotControl(this WebApplication app)
    {
        var group = app.MapGroup("/bots").RequireAuthorization("AdminSession");
        group.MapGet("/", (IBotControlService bots, CancellationToken ct) => bots.ListAsync(ct));
        group.MapPut("/limit", SetLimit);

        // Service-to-service: Svara.Bots, never a browser (no admin session, no CORS use).
        app.MapPost("/internal/bots/sync",
                (BotSyncRequest request, IBotControlService bots, CancellationToken ct) => bots.SyncAsync(request, ct))
           .RequireInternalApiKey("Admin:InternalApiKey");

        return app;
    }

    private static async Task<IResult> SetLimit(
        SetBotLimitBody body, HttpContext http, IBotControlService bots, CancellationToken ct)
    {
        if (!http.TryGetAdminId(out var adminId))
            return Results.Unauthorized();

        try
        {
            await bots.SetLimitAsync(adminId, body, ct);
            return Results.NoContent();
        }
        catch (AdminDomainException ex)
        {
            return ex.ToProblem();
        }
    }
}

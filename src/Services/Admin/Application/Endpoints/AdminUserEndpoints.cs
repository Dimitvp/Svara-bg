using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;

namespace Svara.Admin.Application.Endpoints;

/// <summary>
/// Minimal read-only directory of operator accounts — currently just enough for the "request a 2FA
/// reset for a teammate" picker (see SensitiveActionType.ResetAdminTotp). Not a full admin-management
/// feature: no create/edit/deactivate here.
/// </summary>
internal static class AdminUserEndpoints
{
    internal static WebApplication MapAdminUsers(this WebApplication app)
    {
        app.MapGet("/admin-users", List).RequireAuthorization("AdminSession");
        return app;
    }

    private static async Task<IResult> List(IAdminUserRepository adminUsers, CancellationToken ct)
    {
        var users = await adminUsers.ListActiveAsync(ct);
        return Results.Ok(users.Select(u => new AdminUserSummaryDto(u.Id, u.Email, u.DisplayName)));
    }
}

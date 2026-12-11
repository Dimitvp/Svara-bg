using Svara.Shared.Infrastructure.Security;

namespace Svara.Admin.Application.Endpoints;

internal static class AdminSessionHelpers
{
    public static bool TryGetAdminId(this HttpContext http, out Guid adminId) =>
        Guid.TryParse(http.User.GetSubjectId(), out adminId);
}

using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Svara.Identity.Application.Services;
using Svara.Identity.Data;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Identity.Application;

/// <summary>
/// Records a guest's visit when their app refreshes its token, so <see cref="GuestAccountCleaner"/>
/// counts from the last visit and never deletes a guest who still plays. Only observes the request:
/// OpenIddict itself issues the new tokens.
/// </summary>
public sealed class GuestActivityHandler(UserManager<ApplicationUser> userManager, TimeProvider time)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        if (!context.Request.IsRefreshTokenGrantType() || !context.Principal.IsGuest())
            return;

        var user = await userManager.FindByIdAsync(context.Principal.GetSubjectId()!);

        // A guest who has registered since still holds a guest token until they sign in again.
        if (user is not { IsGuest: true })
            return;

        user.LastLoginAt = time.GetUtcNow();
        await userManager.UpdateAsync(user);
    }
}

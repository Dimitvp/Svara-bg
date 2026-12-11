using Microsoft.Extensions.Configuration;
using Svara.Identity.Data;

namespace Svara.Identity.Application;

// Shared by registration (UsersController) and the admin backfill endpoint
// (AdminController) so the welcome + confirmation email pair is always sent together
// and built from the same templates.
public static class WelcomeEmailSender
{
    // Deliberately NOT built from the current request's Scheme/Host: the admin backfill
    // endpoint is only reachable via the server's internal loopback address (never through
    // nginx), so Request.Host there would be "127.0.0.1:5001" instead of the real public
    // domain, producing a confirmation link nobody outside the server could ever open.
    public static string BuildSiteUrl(IConfiguration config)
        => (config["PublicUrl"] ?? "http://localhost:5001").TrimEnd('/');

    public static string BuildConfirmLink(IConfiguration config, string email, string token)
    {
        return $"{BuildSiteUrl(config)}/account/confirm-email"
            + $"?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
    }

    public static async Task SendAsync(
        IEmailSender      emailSender,
        ApplicationUser   user,
        string            confirmLink,
        CancellationToken ct = default)
    {
        var (welcomeSubject, welcomeHtml) = EmailTemplates.WelcomeConfirmation(user.UserName!, confirmLink);
        var (betaSubject, betaHtml) = EmailTemplates.BetaNotice(user.UserName!);

        await emailSender.SendAsync(user.Email!, welcomeSubject, welcomeHtml, ct: ct);
        await emailSender.SendAsync(user.Email!, betaSubject, betaHtml, ct: ct);
    }
}

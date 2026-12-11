using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Data;

namespace Svara.Identity.Pages.Account;

[EnableRateLimiting("Auth")]
public sealed class ConfirmEmailModel : PageModel
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger                      _audit;

    public ConfirmEmailModel(UserManager<ApplicationUser> userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _audit       = loggerFactory.CreateLogger("Audit");
    }

    public bool    Succeeded    { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? email, string? token)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(token))
        {
            ErrorMessage = "Невалиден линк за потвърждение.";
            return Page();
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // Same generic message a valid-but-expired token would produce. Do not
            // reveal whether the email exists.
            ErrorMessage = "Линкът е невалиден или е изтекъл.";
            return Page();
        }

        if (user.EmailConfirmed)
        {
            Succeeded = true;
            return Page();
        }

        var result = await _userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            _audit.LogInformation("Email confirmation failed {Email} from {Ip}", email, ip);
            ErrorMessage = "Линкът е невалиден или е изтекъл.";
            return Page();
        }

        _audit.LogInformation("Email confirmed {Email} from {Ip}", email, ip);
        Succeeded = true;
        return Page();
    }
}

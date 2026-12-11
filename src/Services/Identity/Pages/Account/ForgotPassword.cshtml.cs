using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Application;
using Svara.Identity.Data;

namespace Svara.Identity.Pages.Account;

[EnableRateLimiting("Auth")]
public sealed class ForgotPasswordModel : PageModel
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IEmailSender                 _emailSender;
    private readonly ILogger                      _audit;

    public ForgotPasswordModel(
        UserManager<ApplicationUser> userManager,
        IEmailSender                 emailSender,
        ILoggerFactory                loggerFactory)
    {
        _userManager = userManager;
        _emailSender = emailSender;
        _audit       = loggerFactory.CreateLogger("Audit");
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool Submitted { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var ip   = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var user = await _userManager.FindByEmailAsync(Input.Email);

        // Never reveal whether the email exists. Same generic outcome either way.
        if (user is not null)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var resetLink = Url.Page(
                "/Account/ResetPassword",
                pageHandler: null,
                values: new { email = user.Email, token },
                protocol: Request.Scheme)!;

            await _emailSender.SendAsync(
                user.Email!,
                "Възстановяване на паролата в Свара.bg",
                $"""
                <p>Получихме заявка за възстановяване на паролата на акаунта ти в Свара.bg.</p>
                <p><a href="{resetLink}">Натисни тук, за да зададеш нова парола</a></p>
                <p>Ако не си заявявал/а това, просто пренебрегни този имейл.</p>
                """);

            _audit.LogInformation("Password reset requested {Email} from {Ip}", Input.Email, ip);
        }
        else
        {
            _audit.LogInformation("Password reset requested for unknown email from {Ip}", ip);
        }

        Submitted = true;
        return Page();
    }

    public sealed class InputModel
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;
    }
}

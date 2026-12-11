using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Data;

namespace Svara.Identity.Pages.Account;

[EnableRateLimiting("Auth")]
public sealed class ResetPasswordModel : PageModel
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger                      _audit;

    public ResetPasswordModel(UserManager<ApplicationUser> userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _audit       = loggerFactory.CreateLogger("Audit");
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ErrorMessage { get; private set; }
    public bool Succeeded { get; private set; }

    public void OnGet(string? email, string? token)
    {
        Input.Email = email ?? string.Empty;
        Input.Token = token ?? string.Empty;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            ErrorMessage = "Невалидни данни.";
            return Page();
        }

        if (Input.NewPassword != Input.ConfirmPassword)
        {
            ErrorMessage = "Паролите не съвпадат.";
            return Page();
        }

        var ip   = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var user = await _userManager.FindByEmailAsync(Input.Email);
        if (user is null)
        {
            // Same generic message a valid-but-expired token would produce. Do not
            // reveal whether the email exists.
            ErrorMessage = "Линкът е невалиден или е изтекъл. Заяви нов от страницата за забравена парола.";
            return Page();
        }

        var result = await _userManager.ResetPasswordAsync(user, Input.Token, Input.NewPassword);
        if (!result.Succeeded)
        {
            _audit.LogInformation("Password reset failed {Email} from {Ip}", Input.Email, ip);
            ErrorMessage = string.Join(" ", result.Errors.Select(e => e.Description));
            return Page();
        }

        _audit.LogInformation("Password reset succeeded {Email} from {Ip}", Input.Email, ip);
        Succeeded = true;
        return Page();
    }

    public sealed class InputModel
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Token { get; set; } = string.Empty;

        [Required]
        public string NewPassword { get; set; } = string.Empty;

        [Required]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}

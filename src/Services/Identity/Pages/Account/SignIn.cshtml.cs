using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Application;
using Svara.Identity.Application.Registration;
using Svara.Identity.Data;

namespace Svara.Identity.Pages.Account;

[EnableRateLimiting("Auth")]
public sealed class SignInModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser>   _userManager;
    private readonly IEmailSender                _emailSender;
    private readonly IHumanVerifier              _humanVerifier;
    private readonly IConfiguration              _config;
    private readonly ILogger                     _audit;

    public SignInModel(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser>   userManager,
        IEmailSender                 emailSender,
        IHumanVerifier              humanVerifier,
        IConfiguration              config,
        ILoggerFactory               loggerFactory)
    {
        _signInManager = signInManager;
        _userManager   = userManager;
        _emailSender   = emailSender;
        _humanVerifier = humanVerifier;
        _config        = config;
        _audit         = loggerFactory.CreateLogger("Audit");
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    // Only the resend form carries it: a plain sign-in sends no email.
    [BindProperty(Name = HumanCheck.FormFieldName)]
    public string? TurnstileToken { get; set; }

    public string? ErrorMessage { get; private set; }
    public string? InfoMessage  { get; private set; }

    // Shown alongside ErrorMessage only when the login failed specifically because
    // the account's email is unconfirmed, so the user can request a new link
    // without re-typing their password.
    public bool ShowResendConfirmation { get; private set; }

    public string RegisterUrl =>
        (_config["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/') + "/register";

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            ErrorMessage = "Невалидни данни.";
            return Page();
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        var user = await _userManager.FindByEmailAsync(Input.Email);
        // Bot accounts sign in only through the bots client — never through this page.
        if (user == null || user.IsBot)
        {
            _audit.LogInformation("Login failed {Email} from {Ip}", Input.Email, ip);
            ErrorMessage = "Невалиден имейл или парола.";
            return Page();
        }

        var result = await _signInManager.PasswordSignInAsync(
            user.UserName!, Input.Password, isPersistent: true, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            _audit.LogInformation("Login locked out {Email} from {Ip}", Input.Email, ip);
            ErrorMessage = "Акаунтът е заключен. Опитай отново по-късно.";
            return Page();
        }

        if (result.IsNotAllowed)
        {
            _audit.LogInformation("Login blocked (unconfirmed email) {Email} from {Ip}", Input.Email, ip);
            ErrorMessage = "Моля, потвърди имейла си, преди да влезеш. Провери пощата си за линка, който ти изпратихме при регистрацията.";
            ShowResendConfirmation = true;
            return Page();
        }

        if (!result.Succeeded)
        {
            _audit.LogInformation("Login failed {Email} from {Ip}", Input.Email, ip);
            ErrorMessage = "Невалиден имейл или парола.";
            return Page();
        }

        _audit.LogInformation("Login succeeded {Email} from {Ip}", Input.Email, ip);

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await _userManager.UpdateAsync(user);

        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
            return LocalRedirect(ReturnUrl);

        return LocalRedirect("/");
    }

    // Re-sends the confirmation email for an account that exists but isn't confirmed
    // yet. Always reports the same generic outcome regardless of whether the email
    // matched an account, so this can't be used to enumerate registered addresses.
    public async Task<IActionResult> OnPostResendAsync(CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (!await _humanVerifier.VerifyAsync(TurnstileToken, ip, ct))
        {
            _audit.LogInformation("Confirmation resend blocked (turnstile) from {Ip}", ip);
            ErrorMessage           = HumanCheck.FailedMessage;
            ShowResendConfirmation = true;
            return Page();
        }

        if (!string.IsNullOrWhiteSpace(Input.Email))
        {
            var user = await _userManager.FindByEmailAsync(Input.Email);
            if (user is not null && !user.EmailConfirmed)
            {
                var token       = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                var confirmLink = WelcomeEmailSender.BuildConfirmLink(_config, user.Email!, token);
                var (subject, html) = EmailTemplates.CorrectedConfirmationLink(user.UserName!, confirmLink);

                try
                {
                    await _emailSender.SendAsync(user.Email!, subject, html);
                    _audit.LogInformation("Confirmation email resent {Email} from {Ip}", Input.Email, ip);
                }
                catch (Exception ex)
                {
                    _audit.LogError(ex, "Failed to resend confirmation email {Email} from {Ip}", Input.Email, ip);
                }
            }
        }

        InfoMessage = "Ако този имейл е регистриран и все още не е потвърден, изпратихме нов линк за потвърждение.";
        return Page();
    }

    public sealed class InputModel
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;
    }
}

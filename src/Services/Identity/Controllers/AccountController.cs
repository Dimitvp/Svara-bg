using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Data;
using Svara.Identity.Models;

namespace Svara.Identity.Controllers;

[ApiController]
[Route("account")]
[EnableRateLimiting("Auth")]
public sealed class AccountController : ControllerBase
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger _audit;

    public AccountController(SignInManager<ApplicationUser> signInManager, ILoggerFactory loggerFactory)
    {
        _signInManager = signInManager;
        _audit         = loggerFactory.CreateLogger("Audit");
    }

    /// Cookie-based login used by the OIDC authorize endpoint redirect flow.
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var result = await _signInManager.PasswordSignInAsync(
            request.Email, request.Password, isPersistent: true, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            _audit.LogInformation("Login locked out {Email} from {Ip}", request.Email, ip);
            return StatusCode(429, "Акаунтът е заключен. Опитай отново по-късно.");
        }
        if (result.IsNotAllowed)
        {
            _audit.LogInformation("Login blocked (unconfirmed email) {Email} from {Ip}", request.Email, ip);
            return Unauthorized("Моля, потвърди имейла си, преди да влезеш.");
        }
        if (!result.Succeeded)
        {
            _audit.LogInformation("Login failed {Email} from {Ip}", request.Email, ip);
            return Unauthorized("Невалиден имейл адрес или парола.");
        }

        _audit.LogInformation("Login succeeded {Email} from {Ip}", request.Email, ip);

        var user = await _signInManager.UserManager.FindByEmailAsync(request.Email);
        if (user is not null)
        {
            user.LastLoginAt = DateTimeOffset.UtcNow;
            await _signInManager.UserManager.UpdateAsync(user);
        }

        if (!string.IsNullOrEmpty(request.ReturnUrl) && Url.IsLocalUrl(request.ReturnUrl))
            return LocalRedirect(request.ReturnUrl);

        return Ok();
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        _audit.LogInformation("Logout {User}", User.Identity?.Name ?? "unknown");
        await _signInManager.SignOutAsync();
        return Ok();
    }
}

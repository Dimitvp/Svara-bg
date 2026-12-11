using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Validation.AspNetCore;
using Svara.Identity.Application;
using Svara.Identity.Application.Registration;
using Svara.Identity.Application.Services;
using Svara.Identity.Data;
using Svara.Identity.Models;
using Svara.Shared.IntegrationEvents;

namespace Svara.Identity.Controllers;

[ApiController]
[Route("users")]
[EnableRateLimiting("Auth")]
public sealed class UsersController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext       _db;
    private readonly IWebHostEnvironment        _env;
    private readonly IEmailSender               _emailSender;
    private readonly IConfiguration             _config;
    private readonly ILogger<UsersController>  _logger;
    private readonly ILogger                    _audit;
    private readonly IPlayerRegisteredEventPublisher _playerRegisteredPublisher;
    private readonly RegistrationGuard          _registrationGuard;

    public UsersController(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        IWebHostEnvironment env,
        IEmailSender emailSender,
        IConfiguration config,
        ILogger<UsersController> logger,
        ILoggerFactory loggerFactory,
        IPlayerRegisteredEventPublisher playerRegisteredPublisher,
        RegistrationGuard registrationGuard)
    {
        _userManager = userManager;
        _db          = db;
        _env         = env;
        _emailSender = emailSender;
        _config      = config;
        _logger      = logger;
        _audit       = loggerFactory.CreateLogger("Audit");
        _playerRegisteredPublisher = playerRegisteredPublisher;
        _registrationGuard         = registrationGuard;
    }

    private string DefaultsDirectory =>
        Path.Combine(_env.ContentRootPath, "wwwroot/avatars-defaults");

    [HttpGet("search")]
    [Authorize]
    [DisableRateLimiting]
    public async Task<IActionResult> Search([FromQuery] string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            return BadRequest(new { error = "Минимум 2 символа." });

        var callerId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? User.FindFirstValue("sub");

        var results = await _userManager.Users
            .Where(u => u.UserName!.Contains(q) && u.Id != callerId)
            .OrderBy(u => u.UserName)
            .Take(10)
            .Select(u => new { userId = u.Id, username = u.UserName })
            .ToListAsync(ct);

        return Ok(new { users = results });
    }

    // Stable per-user avatar URL used in JWT picture claims.
    // Redirects to the current actual avatar file, so tokens never go stale
    // even when the user uploads a new photo and the old file is deleted.
    [HttpGet("{userId}/avatar")]
    [AllowAnonymous]
    [DisableRateLimiting]
    public async Task<IActionResult> GetUserAvatar(string userId)
    {
        var profile = await _db.UserProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId);

        if (profile?.AvatarUrl is not { Length: > 0 } avatarUrl)
            return NotFound();

        return Redirect(avatarUrl);
    }

    // Called when a registration (or guest upgrade) form opens.
    [HttpGet("register/form")]
    public RegistrationForm OpenRegistrationForm() => _registrationGuard.OpenForm();

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var ip = ClientIp;
        if (await RejectBotAsync(request, ip, ct) is { } rejection)
            return rejection;

        var user = new ApplicationUser { UserName = request.DisplayName, Email = request.Email };
        var result = await _userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
            _logger.LogWarning("Registration failed for {Email}: {Errors}", request.Email, errorCodes);

            // Duplicate email/username errors are mapped to a generic message to prevent
            // account enumeration — an attacker must not learn whether an email is registered.
            return BadRequest(MapDuplicateAccountErrors(result.Errors,
                "Регистрацията не успя. Имейлът или потребителското иme вероятно вече съществуват."));
        }

        var avatarUrl = DefaultAvatarPicker.Pick(user.Id, DefaultsDirectory, request.DefaultAvatarUrl);
        _db.UserProfiles.Add(new UserProfile { UserId = user.Id, AvatarUrl = avatarUrl });
        await _db.SaveChangesAsync();

        _registrationGuard.RecordRegistration(ip);
        _audit.LogInformation("Registration succeeded {Email} from {Ip}", request.Email, ip);

        // Lets Stats create the player's row immediately, so a brand-new player's
        // display name resolves correctly everywhere (chat, player cards) before
        // they've ever finished a round.
        await PublishPlayerRegisteredAsync(user, ct);

        await SendWelcomeEmailsAsync(user);

        return Created($"/users/{user.Id}", new { user.Id, user.Email, DisplayName = user.UserName });
    }

    // Converts a guest trial account into a full account, in place: same Id, so the
    // guest's chips/avatar/history carry over untouched. This is also the first time
    // a guest ever picks their own username/email/password — they couldn't before.
    [HttpPost("upgrade")]
    [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
    public async Task<IActionResult> UpgradeGuest(UpgradeGuestRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        var user = userId is null ? null : await _userManager.FindByIdAsync(userId);
        if (user is null) return Unauthorized();

        if (!user.IsGuest)
            return BadRequest(new { error = "Акаунтът вече е регистриран." });

        var ip = ClientIp;
        if (await RejectBotAsync(request, ip, ct) is { } rejection)
            return rejection;

        var genericDuplicateMessage = "Имейлът или потребителското иme вероятно вече съществуват.";

        var emailResult = await _userManager.SetEmailAsync(user, request.Email);
        if (!emailResult.Succeeded)
            return BadRequest(MapDuplicateAccountErrors(emailResult.Errors, genericDuplicateMessage));

        var usernameResult = await _userManager.SetUserNameAsync(user, request.DisplayName);
        if (!usernameResult.Succeeded)
            return BadRequest(MapDuplicateAccountErrors(usernameResult.Errors, genericDuplicateMessage));

        var passwordResult = await _userManager.AddPasswordAsync(user, request.Password);
        if (!passwordResult.Succeeded)
            return BadRequest(passwordResult.Errors.Select(e => e.Description));

        user.IsGuest = false;
        await _userManager.UpdateAsync(user);

        _registrationGuard.RecordRegistration(ip);
        _audit.LogInformation("Guest account {UserId} upgraded to {Email} from {Ip}", user.Id, request.Email, ip);

        // Guests never triggered this at session creation (unlike Register()), so this
        // is the point Stats first learns about them as a tracked player.
        await PublishPlayerRegisteredAsync(user, ct);

        await SendWelcomeEmailsAsync(user);

        return Ok(new { user.Id, user.Email, DisplayName = user.UserName });
    }

    private string ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private async Task<IActionResult?> RejectBotAsync(IRegistrationProof proof, string ip, CancellationToken ct)
    {
        var rejection = await _registrationGuard.CheckAsync(proof, ip, ct);
        if (rejection is null) return null;

        _audit.LogInformation("Registration blocked ({Reason}) from {Ip}", rejection.Reason, ip);
        return StatusCode(rejection.StatusCode, rejection.Message);
    }

    // Duplicate email/username errors are mapped to a generic message to prevent
    // account enumeration — an attacker must not learn whether an email is registered.
    private static IEnumerable<string> MapDuplicateAccountErrors(IEnumerable<IdentityError> errors, string genericMessage)
        => errors.Select(e => e.Code is "DuplicateEmail" or "DuplicateUserName" ? genericMessage : e.Description);

    // Never let a RabbitMQ hiccup fail a registration that otherwise succeeded: the
    // account already exists at this point, so a broker outage is an infra concern to
    // log and move on from, not a reason to reject the user. ChatEndpoints still falls
    // back to a generic display name if Stats never receives this event.
    private async Task PublishPlayerRegisteredAsync(ApplicationUser user, CancellationToken ct)
    {
        try
        {
            await _playerRegisteredPublisher.PublishAsync(new PlayerRegisteredEvent(
                EventId:     Guid.NewGuid(),
                OccurredAt:  DateTimeOffset.UtcNow,
                PlayerId:    Guid.Parse(user.Id),
                DisplayName: user.UserName!), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish PlayerRegisteredEvent for {UserId}", user.Id);
        }
    }

    // Never let a flaky mail relay fail a registration that otherwise succeeded -
    // the account already exists at this point, so an email hiccup is an infra
    // concern to log and move on from, not a reason to reject the user.
    private async Task SendWelcomeEmailsAsync(ApplicationUser user)
    {
        try
        {
            var confirmToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var confirmLink = WelcomeEmailSender.BuildConfirmLink(_config, user.Email!, confirmToken);

            await WelcomeEmailSender.SendAsync(_emailSender, user, confirmLink);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send welcome/confirmation emails to {Email}", user.Email);
        }
    }

}

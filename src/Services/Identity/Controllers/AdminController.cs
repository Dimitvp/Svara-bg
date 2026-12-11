using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Validation.AspNetCore;
using Svara.Identity.Application;
using Svara.Identity.Application.Dtos;
using Svara.Identity.Application.Services;
using Svara.Identity.Data;

namespace Svara.Identity.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(
    AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
    Roles = "Admin")]
public sealed class AdminController : ControllerBase
{
    private readonly ApplicationDbContext         _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAdminOperationsService      _adminOperations;
    private readonly IReplenishmentService        _replenishment;
    private readonly IEmailSender                 _emailSender;
    private readonly IConfiguration               _config;

    private const string DefaultMeetupHour = "21:00";

    public AdminController(
        ApplicationDbContext         db,
        UserManager<ApplicationUser> userManager,
        IAdminOperationsService      adminOperations,
        IReplenishmentService        replenishment,
        IEmailSender                 emailSender,
        IConfiguration               config)
    {
        _db              = db;
        _userManager     = userManager;
        _adminOperations = adminOperations;
        _replenishment   = replenishment;
        _emailSender     = emailSender;
        _config          = config;
    }

    // ── Users ─────────────────────────────────────────────────────────────────
    // Delegates to IAdminOperationsService, shared with the internal endpoints the separate
    // Svara.Admin service calls (Svara.Identity.Controllers.AdminInternalController), so the two
    // access paths can never drift on business rules like "deductions never go below zero".

    [HttpGet("users")]
    public async Task<IActionResult> ListUsers(
        [FromQuery] int     page   = 1,
        [FromQuery] int     size   = 20,
        [FromQuery] string? search = null,
        CancellationToken   ct     = default)
        => Ok(await _adminOperations.ListUsersAsync(page, size, search, ct));

    [HttpGet("users/{userId}")]
    public async Task<IActionResult> GetUser(string userId, CancellationToken ct)
    {
        var detail = await _adminOperations.GetUserAsync(userId, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost("users/{userId}/ban")]
    public async Task<IActionResult> BanUser(string userId, [FromBody] BanUserBody body, CancellationToken ct)
        => (await _adminOperations.BanUserAsync(userId, body.DurationDays, body.Reason, ct)) switch
        {
            AdminActionResult.InvalidInput => BadRequest("DurationDays must be positive."),
            AdminActionResult.UserNotFound => NotFound(),
            _                               => NoContent(),
        };

    [HttpPost("users/{userId}/unban")]
    public async Task<IActionResult> UnbanUser(string userId, [FromBody] UnbanUserBody body, CancellationToken ct)
        => (await _adminOperations.UnbanUserAsync(userId, body.Reason, ct)) == AdminActionResult.UserNotFound
            ? NotFound()
            : NoContent();

    [HttpPatch("users/{userId}/chips")]
    public async Task<IActionResult> AdjustChips(
        string userId, [FromBody] AdminAdjustChipsBody body, CancellationToken ct)
        => (await _adminOperations.AdjustChipsAsync(userId, body.Delta, body.Reason, ct)) switch
        {
            AdminActionResult.InvalidInput => BadRequest("Delta must be non-zero."),
            AdminActionResult.UserNotFound => NotFound(),
            _                               => NoContent(),
        };

    // ── Emails ────────────────────────────────────────────────────────────────

    // Backfill / resend tool: sends the welcome + confirmation email pair to an
    // arbitrary set of existing users (e.g. accounts registered before this feature
    // shipped, or a user who lost their original confirmation link).
    [HttpPost("users/send-welcome-emails")]
    public async Task<IActionResult> SendWelcomeEmails(
        [FromBody] SendWelcomeEmailsBody body,
        CancellationToken ct)
    {
        if (body.Emails is not { Length: > 0 })
            return BadRequest("Emails must contain at least one address.");

        var results = new List<SendWelcomeEmailResult>();

        foreach (var email in body.Emails.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null)
            {
                results.Add(new SendWelcomeEmailResult(email, false, "not found"));
                continue;
            }

            var confirmToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var confirmLink = WelcomeEmailSender.BuildConfirmLink(_config, user.Email!, confirmToken);

            await WelcomeEmailSender.SendAsync(_emailSender, user, confirmLink, ct);
            results.Add(new SendWelcomeEmailResult(email, true, null));
        }

        return Ok(results);
    }

    // Sends only a corrected confirmation link with a short apology, for users who already
    // received a working welcome email but a broken confirm link (e.g. one generated from a
    // request that didn't go through the public domain). Does not repeat the beta-notice email.
    [HttpPost("users/resend-confirmation-link")]
    public async Task<IActionResult> ResendConfirmationLink(
        [FromBody] SendWelcomeEmailsBody body,
        CancellationToken ct)
    {
        if (body.Emails is not { Length: > 0 })
            return BadRequest("Emails must contain at least one address.");

        var results = new List<SendWelcomeEmailResult>();

        foreach (var email in body.Emails.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null)
            {
                results.Add(new SendWelcomeEmailResult(email, false, "not found"));
                continue;
            }

            var confirmToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var confirmLink = WelcomeEmailSender.BuildConfirmLink(_config, user.Email!, confirmToken);

            var (subject, html) = EmailTemplates.CorrectedConfirmationLink(user.UserName!, confirmLink);
            await _emailSender.SendAsync(user.Email!, subject, html, ct: ct);
            results.Add(new SendWelcomeEmailResult(email, true, null));
        }

        return Ok(results);
    }

    // Launch announcement promised by the BetaNotice email: tells every real player (no bots,
    // guests or currently banned accounts) that the site is ready and proposes a shared evening
    // hour. Emails narrows the send to those addresses (e.g. a test to yourself first); DryRun
    // returns the recipient list without sending anything.
    [HttpPost("users/send-launch-invitations")]
    public async Task<IActionResult> SendLaunchInvitations(
        [FromBody] SendLaunchInvitationsBody body,
        CancellationToken ct)
    {
        var meetupHour = body.MeetupHour ?? DefaultMeetupHour;
        if (!TimeOnly.TryParseExact(meetupHour, "H:mm", out _))
            return BadRequest("MeetupHour must look like 21:00.");

        var now = DateTimeOffset.UtcNow;
        var recipientsQuery = _db.Users.Where(u =>
            !u.IsBot && !u.IsGuest && u.Email != null
            && (u.LockoutEnd == null || u.LockoutEnd <= now));

        if (body.Emails is { Length: > 0 })
        {
            var normalizedEmails = body.Emails.Select(_userManager.NormalizeEmail).ToArray();
            recipientsQuery = recipientsQuery.Where(u => normalizedEmails.Contains(u.NormalizedEmail!));
        }

        var recipients = await recipientsQuery
            .OrderBy(u => u.RegisteredAt)
            .Select(u => new { u.UserName, u.Email })
            .ToListAsync(ct);

        if (body.DryRun)
            return Ok(recipients.Select(r => new SendWelcomeEmailResult(r.Email!, false, "dry run")));

        var siteUrl = WelcomeEmailSender.BuildSiteUrl(_config);
        var results = new List<SendWelcomeEmailResult>();

        // One failed address must not abort the whole batch - it is reported and the rest go out.
        foreach (var recipient in recipients)
        {
            var (subject, html) = EmailTemplates.LaunchInvitation(recipient.UserName!, siteUrl, meetupHour);
            try
            {
                await _emailSender.SendAsync(recipient.Email!, subject, html, ct: ct);
                results.Add(new SendWelcomeEmailResult(recipient.Email!, true, null));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(new SendWelcomeEmailResult(recipient.Email!, false, ex.Message));
            }
        }

        return Ok(results);
    }

    // ── Replenishment ─────────────────────────────────────────────────────────

    [HttpGet("replenishment/history")]
    public async Task<IActionResult> GetReplenishmentHistory(
        [FromQuery] string?   playerId = null,
        [FromQuery] DateTime? from     = null,
        [FromQuery] DateTime? to       = null,
        CancellationToken     ct       = default)
    {
        var query = _db.ChipReplenishments.AsQueryable();

        if (!string.IsNullOrEmpty(playerId))
            query = query.Where(r => r.UserId == playerId);

        if (from.HasValue)
            query = query.Where(r => r.TriggeredAt >= from.Value);

        if (to.HasValue)
            query = query.Where(r => r.TriggeredAt <= to.Value);

        var records = await query
            .OrderByDescending(r => r.TriggeredAt)
            .Select(r => new ReplenishmentHistoryEntry(
                r.Id, r.UserId, r.AmountAdded, r.BalanceBefore, r.BalanceAfter,
                r.Reason.ToString(), r.TriggeredAt))
            .ToListAsync(ct);

        return Ok(records);
    }

    [HttpPost("replenishment/trigger")]
    public async Task<IActionResult> TriggerReplenishment(
        [FromBody] TriggerReplenishmentBody body,
        CancellationToken ct)
    {
        if (body.Type is not "daily")
            return BadRequest("Type must be 'daily'.");

        if (!string.IsNullOrEmpty(body.UserId))
            await _replenishment.RunDailyReplenishmentForUserAsync(body.UserId, ct);
        else
            await _replenishment.RunDailyReplenishmentAsync(ct);

        return NoContent();
    }
}

// ── Request / response models ─────────────────────────────────────────────────
// AdminUserEntry, AdminUserDetail, PagedResult<T>, and ReplenishmentHistoryEntry now live in
// Svara.Identity.Application.Dtos, shared with AdminInternalController.

public sealed record SendWelcomeEmailsBody(string[] Emails);
public sealed record SendLaunchInvitationsBody(string[]? Emails = null, bool DryRun = false, string? MeetupHour = null);
public sealed record SendWelcomeEmailResult(string Email, bool Sent, string? Error);
public sealed record BanUserBody(int? DurationDays, string Reason);
public sealed record UnbanUserBody(string Reason);
public sealed record AdminAdjustChipsBody(decimal Delta, string Reason);
public sealed record TriggerReplenishmentBody(string Type, string? UserId = null);

using Microsoft.AspNetCore.Mvc;
using Svara.Identity.Application.Dtos;
using Svara.Identity.Application.Services;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Identity.Controllers;

/// <summary>
/// Service-to-service player administration for the separate Svara.Admin service, gated by the
/// shared X-Internal-Key header (no user JWT: Svara.Admin's operator accounts are a different
/// identity plane, not OpenIddict-issued, so they can't satisfy AdminController's
/// [Authorize(Roles = "Admin")]). Delegates to the same IAdminOperationsService as
/// AdminController, so the two access paths can never drift on business rules.
/// </summary>
[ApiController]
[Route("api/internal/admin")]
public sealed class AdminInternalController : ControllerBase
{
    private readonly IAdminOperationsService _adminOperations;
    private readonly IConfiguration          _config;

    public AdminInternalController(IAdminOperationsService adminOperations, IConfiguration config)
    {
        _adminOperations = adminOperations;
        _config          = config;
    }

    [HttpGet("users")]
    public async Task<IActionResult> ListUsers(
        [FromQuery] int     page   = 1,
        [FromQuery] int     size   = 20,
        [FromQuery] string? search = null,
        CancellationToken   ct     = default)
    {
        if (Reject(out var rejection)) return rejection;
        return Ok(await _adminOperations.ListUsersAsync(page, size, search, ct));
    }

    [HttpGet("users/{userId}")]
    public async Task<IActionResult> GetUser(string userId, CancellationToken ct)
    {
        if (Reject(out var rejection)) return rejection;

        var detail = await _adminOperations.GetUserAsync(userId, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost("users/{userId}/ban")]
    public async Task<IActionResult> BanUser(
        string userId, [FromBody] InternalBanUserBody body, CancellationToken ct)
    {
        if (Reject(out var rejection)) return rejection;

        return (await _adminOperations.BanUserAsync(userId, body.DurationDays, body.Reason, ct)) switch
        {
            AdminActionResult.InvalidInput => BadRequest("DurationDays must be positive."),
            AdminActionResult.UserNotFound => NotFound(),
            _                               => NoContent(),
        };
    }

    [HttpPost("users/{userId}/unban")]
    public async Task<IActionResult> UnbanUser(
        string userId, [FromBody] InternalUnbanUserBody body, CancellationToken ct)
    {
        if (Reject(out var rejection)) return rejection;

        return (await _adminOperations.UnbanUserAsync(userId, body.Reason, ct)) == AdminActionResult.UserNotFound
            ? NotFound()
            : NoContent();
    }

    [HttpPatch("users/{userId}/chips")]
    public async Task<IActionResult> AdjustChips(
        string userId, [FromBody] InternalAdjustChipsBody body, CancellationToken ct)
    {
        if (Reject(out var rejection)) return rejection;

        return (await _adminOperations.AdjustChipsAsync(userId, body.Delta, body.Reason, ct)) switch
        {
            AdminActionResult.InvalidInput => BadRequest("Delta must be non-zero."),
            AdminActionResult.UserNotFound => NotFound(),
            _                               => NoContent(),
        };
    }

    // Mirrors the manual check already used by InternalController for the player-chips endpoints:
    // fails closed (503) if the key isn't configured at all, so a misconfigured deploy can't
    // accidentally expose these endpoints unauthenticated.
    private bool Reject(out IActionResult rejection)
    {
        var apiKey = _config["Identity:InternalApiKey"];
        if (string.IsNullOrEmpty(apiKey))
        {
            rejection = StatusCode(StatusCodes.Status503ServiceUnavailable);
            return true;
        }

        if (!InternalApiKey.Matches(Request.Headers[InternalApiKey.HeaderName], apiKey))
        {
            rejection = Unauthorized();
            return true;
        }

        rejection = null!;
        return false;
    }
}

public sealed record InternalBanUserBody(int? DurationDays, string Reason);
public sealed record InternalUnbanUserBody(string Reason);
public sealed record InternalAdjustChipsBody(decimal Delta, string Reason);

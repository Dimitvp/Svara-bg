using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Svara.Identity.Data;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Identity.Controllers;

[ApiController]
[Route("api/internal")]
public sealed class InternalController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _config;

    public InternalController(ApplicationDbContext db, IConfiguration config)
    {
        _db     = db;
        _config = config;
    }

    [HttpGet("players/{userId:guid}/chips")]
    public async Task<IActionResult> GetChips(Guid userId)
    {
        var apiKey = _config["Identity:InternalApiKey"];
        if (string.IsNullOrEmpty(apiKey)) return StatusCode(503);

        if (!InternalApiKey.Matches(Request.Headers[InternalApiKey.HeaderName], apiKey))
            return Unauthorized();

        var id = userId.ToString();
        var profile = await _db.UserProfiles.FindAsync(id);
        if (profile is null) return NotFound();

        return Ok(new { chips = profile.Chips });
    }

    /// <summary>
    /// Credits a positive amount to a player's balance. F1a: negative deltas (debits) must go
    /// through <see cref="DebitChips"/> instead, which enforces sufficient balance atomically —
    /// this endpoint no longer clamps a negative delta to a zero floor, it rejects it outright.
    /// </summary>
    [HttpPatch("players/{userId:guid}/chips")]
    public async Task<IActionResult> AdjustChips(Guid userId, [FromBody] AdjustChipsBody body, CancellationToken ct)
    {
        var apiKey = _config["Identity:InternalApiKey"];
        if (string.IsNullOrEmpty(apiKey)) return StatusCode(503);

        if (!InternalApiKey.Matches(Request.Headers[InternalApiKey.HeaderName], apiKey))
            return Unauthorized();

        if (body.Delta < 0)
            return Problem(
                detail: "Negative deltas are not accepted here — use POST api/internal/chips/{userId}/debit.",
                statusCode: StatusCodes.Status400BadRequest);

        var id = userId.ToString();
        // Single conditional UPDATE, no read-then-write — a concurrent debit racing against this
        // credit can't be lost or overwritten by either side reading a stale Chips value.
        var rowsAffected = await _db.UserProfiles
            .Where(p => p.UserId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Chips, p => p.Chips + body.Delta), ct);

        if (rowsAffected == 0) return NotFound();

        return NoContent();
    }

    /// <summary>
    /// Atomically debits <paramref name="body"/>.Amount from a player's balance in a single
    /// conditional UPDATE (WHERE Chips >= Amount) — no read-then-write, so two concurrent debits
    /// racing against the same balance cannot both succeed against chips that aren't there.
    /// </summary>
    [HttpPost("chips/{userId:guid}/debit")]
    public async Task<IActionResult> DebitChips(Guid userId, [FromBody] DebitChipsBody body, CancellationToken ct)
    {
        var apiKey = _config["Identity:InternalApiKey"];
        if (string.IsNullOrEmpty(apiKey)) return StatusCode(503);

        if (!InternalApiKey.Matches(Request.Headers[InternalApiKey.HeaderName], apiKey))
            return Unauthorized();

        if (body.Amount <= 0)
            return Problem(detail: "Amount must be positive.", statusCode: StatusCodes.Status400BadRequest);

        var id = userId.ToString();
        var rowsAffected = await _db.UserProfiles
            .Where(p => p.UserId == id && p.Chips >= body.Amount)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Chips, p => p.Chips - body.Amount), ct);

        if (rowsAffected == 0)
            return Problem(
                detail: "Insufficient balance, or no such user.",
                statusCode: StatusCodes.Status409Conflict);

        var newBalance = await _db.UserProfiles
            .Where(p => p.UserId == id)
            .Select(p => p.Chips)
            .SingleAsync(ct);

        return Ok(new { newBalance });
    }

    /// <summary>
    /// Tops a house bot's balance up to <see cref="RefillBotBody.TargetChips"/> (never lowers it),
    /// and returns the balance with the avatar the bot shows at the table.
    /// Bots only — any other account is 404, so this can't mint chips for a player. A single
    /// conditional UPDATE, so it can't overwrite a concurrent buy-in debit with a stale balance.
    /// </summary>
    [HttpPost("bots/{userId:guid}/refill")]
    public async Task<IActionResult> RefillBot(Guid userId, [FromBody] RefillBotBody body, CancellationToken ct)
    {
        var apiKey = _config["Identity:InternalApiKey"];
        if (string.IsNullOrEmpty(apiKey)) return StatusCode(503);

        if (!InternalApiKey.Matches(Request.Headers[InternalApiKey.HeaderName], apiKey))
            return Unauthorized();

        if (body.TargetChips is <= 0 or > MaxBotRefill)
            return Problem(
                detail: $"TargetChips must be between 0 and {MaxBotRefill}.",
                statusCode: StatusCodes.Status400BadRequest);

        var id = userId.ToString();
        if (!await _db.Users.AnyAsync(u => u.Id == id && u.IsBot, ct)) return NotFound();

        await _db.UserProfiles
            .Where(p => p.UserId == id && p.Chips < body.TargetChips)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Chips, body.TargetChips), ct);

        var account = await _db.UserProfiles
            .Where(p => p.UserId == id)
            .Select(p => new RefilledBot(p.Chips, p.AvatarUrl))
            .SingleOrDefaultAsync(ct);

        return account is null ? NotFound() : Ok(account);
    }

    private const decimal MaxBotRefill = 1_000_000m;
}

public sealed record RefillBotBody(decimal TargetChips);

/// <summary>A bot's account as it sits down: its balance, and the avatar to show at the table.</summary>
public sealed record RefilledBot(decimal Chips, string? AvatarUrl);
public sealed record AdjustChipsBody(decimal Delta);
public sealed record DebitChipsBody(decimal Amount, string Reason);

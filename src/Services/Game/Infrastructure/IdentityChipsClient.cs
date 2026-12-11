using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure;

public sealed class IdentityChipsClient : IIdentityChipsService
{
    private readonly HttpClient _http;
    private readonly ILogger<IdentityChipsClient> _logger;

    public IdentityChipsClient(HttpClient http, ILogger<IdentityChipsClient> logger)
    {
        _http   = http;
        _logger = logger;
    }

    public async Task<ChipDebitResult> TryDebitAsync(
        PlayerId playerId, decimal amount, string reason, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PostAsJsonAsync(
                $"api/internal/chips/{playerId.Value}/debit",
                new { amount, reason },
                ct);

            if (response.IsSuccessStatusCode)
                return ChipDebitResult.Success;

            if (response.StatusCode == HttpStatusCode.Conflict)
                return ChipDebitResult.InsufficientBalance;

            _logger.LogError("Chip debit {Amount} for {PlayerId} ({Reason}) failed: HTTP {Status}",
                amount, playerId.Value, reason, (int)response.StatusCode);
            return ChipDebitResult.Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Chip debit {Amount} for {PlayerId} ({Reason}) failed",
                amount, playerId.Value, reason);
            return ChipDebitResult.Unavailable;
        }
    }

    public async Task<ChipCreditResult> AddChipsAsync(PlayerId playerId, decimal delta, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PatchAsJsonAsync(
                $"api/internal/players/{playerId.Value}/chips",
                new { delta },
                ct);
            if (response.IsSuccessStatusCode) return ChipCreditResult.Credited;
            if (response.StatusCode == HttpStatusCode.NotFound) return ChipCreditResult.PlayerNotFound;
            // BUG-7: a failed delta means real chips were not persisted (lost buy-in or refund) — Error, not Warning.
            _logger.LogError("Chip delta {Delta} sync failed for {PlayerId}: HTTP {Status}",
                delta, playerId.Value, (int)response.StatusCode);
            return ChipCreditResult.Failed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Chip delta {Delta} sync failed for {PlayerId}", delta, playerId.Value);
            return ChipCreditResult.Failed;
        }
    }

    public async Task<decimal?> GetChipsAsync(PlayerId playerId, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"api/internal/players/{playerId.Value}/chips", ct);
            if (!response.IsSuccessStatusCode) return null;
            var body = await response.Content.ReadFromJsonAsync<ChipsResponse>(ct);
            return body?.Chips;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Chip balance fetch failed for {PlayerId}", playerId.Value);
            return null;
        }
    }

    private sealed record ChipsResponse(decimal Chips);
}

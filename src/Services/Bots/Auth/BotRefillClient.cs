using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Svara.Bots.Auth;

/// <summary>A bot's account after a refill, as Identity returns it.</summary>
internal sealed record RefilledAccount(decimal Chips, string? AvatarUrl);

/// <summary>
/// Tops a bot's account up before it buys in (Identity's bot-only refill endpoint, B2), so a bot
/// that keeps losing never runs out. It never lowers a balance, so calling it every time is safe.
/// </summary>
internal sealed class BotRefillClient(HttpClient http, IOptions<BotOptions> options, ILogger<BotRefillClient> logger)
{
    /// <summary>The refilled account, or null when Identity could not refill it.</summary>
    public async Task<RefilledAccount?> RefillAsync(string account, Guid playerId, CancellationToken ct)
    {
        var bots = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(new Uri(bots.IdentityUrl!), $"/api/internal/bots/{playerId}/refill"))
        {
            Content = JsonContent.Create(new { targetChips = bots.RefillTo }),
        };
        request.Headers.Add("X-Internal-Key", bots.IdentityInternalKey);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<RefilledAccount>(ct);

            logger.LogWarning("Refill of bot {Account} returned {Status}.", account, (int)response.StatusCode);
        }
        catch (HttpRequestException ex)
        {
            // Not fatal: the buy-in still works while the balance lasts.
            logger.LogWarning(ex, "Refill of bot {Account} failed.", account);
        }
        return null;
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Svara.Bots.Auth;

/// <summary>An access token for one bot, with the bot's player id (the token's "sub").</summary>
internal sealed record BotToken(string AccessToken, Guid PlayerId, DateTimeOffset ExpiresAt);

internal enum TokenOutcome { Issued, RateLimited, Rejected, Unavailable }

internal sealed record TokenResponse(TokenOutcome Outcome, BotToken? Token = null, string? Error = null);

/// <summary>Asks Identity for a bot token: password grant through the <c>svara-bots</c> client.</summary>
internal sealed class BotTokenClient(HttpClient http, IOptions<BotOptions> options, TimeProvider time)
{
    public const string ClientId = "svara-bots";

    public async Task<TokenResponse> RequestAsync(string account, CancellationToken ct)
    {
        var bots = options.Value;
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"]    = "password",
            ["client_id"]     = ClientId,
            ["client_secret"] = bots.ClientSecret!,
            ["username"]      = account,
            ["password"]      = bots.Password!,
            ["scope"]         = "openid game",
        });

        using var response = await http.PostAsync(new Uri(new Uri(bots.IdentityUrl!), "/connect/token"), form, ct);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return new TokenResponse(TokenOutcome.RateLimited);

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            // 4xx is a configuration problem (wrong secret or password, unknown bot); 5xx is Identity.
            var outcome = (int)response.StatusCode < 500 ? TokenOutcome.Rejected : TokenOutcome.Unavailable;
            return new TokenResponse(outcome, Error: $"{(int)response.StatusCode} {ErrorOf(body)}");
        }

        var payload = JsonSerializer.Deserialize<TokenPayload>(body)
            ?? throw new InvalidOperationException("Identity returned an empty token response.");

        return new TokenResponse(TokenOutcome.Issued, new BotToken(
            payload.AccessToken,
            SubjectOf(payload.AccessToken),
            time.GetUtcNow().AddSeconds(payload.ExpiresIn)));
    }

    // The token comes straight from our own Identity over the internal network and Game validates
    // it on every use; the bot only needs to know which player it is.
    internal static Guid SubjectOf(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2) throw new FormatException("Not a JWT.");

        var json = Encoding.UTF8.GetString(Base64UrlDecode(parts[1]));
        using var doc = JsonDocument.Parse(json);
        return Guid.Parse(doc.RootElement.GetProperty("sub").GetString()!);
    }

    private static byte[] Base64UrlDecode(string segment)
    {
        var s = segment.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private static string ErrorOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var error) ? error.GetString() ?? "" : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    private sealed record TokenPayload(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")]   int    ExpiresIn);
}

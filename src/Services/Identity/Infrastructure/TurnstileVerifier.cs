using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Svara.Identity.Application.Registration;

namespace Svara.Identity.Infrastructure;

/// <summary>
/// Cloudflare Turnstile server-side check (https://developers.cloudflare.com/turnstile/get-started/server-side-validation/).
/// Turnstile is a standalone service: only the widget script and this call go to Cloudflare.
/// </summary>
public sealed class TurnstileVerifier : IHumanVerifier
{
    public static readonly Uri SiteVerifyUrl = new("https://challenges.cloudflare.com/turnstile/v0/siteverify");

    private readonly HttpClient _http;
    private readonly RegistrationProtectionOptions _options;
    private readonly ILogger<TurnstileVerifier> _logger;

    public TurnstileVerifier(HttpClient http, IOptions<RegistrationProtectionOptions> options, ILogger<TurnstileVerifier> logger)
    {
        _http    = http;
        _options = options.Value;
        _logger  = logger;
    }

    public async Task<bool> VerifyAsync(string? token, string remoteIp, CancellationToken ct)
    {
        if (!_options.IsTurnstileEnabled) return true;
        if (string.IsNullOrEmpty(token))  return false;

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["secret"]   = _options.TurnstileSecretKey!,
            ["response"] = token,
            ["remoteip"] = remoteIp,
        });

        try
        {
            using var response = await _http.PostAsync(SiteVerifyUrl, form, ct);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);

            if (result is { Success: true }) return true;

            _logger.LogInformation("Turnstile rejected a token: {ErrorCodes}",
                string.Join(", ", result?.ErrorCodes ?? []));
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Fail open: a Cloudflare outage must not stop real people from registering. Bots
            // cannot cause the outage, and the honeypot, form timing and IP throttle still apply.
            _logger.LogError(ex, "Turnstile verification unavailable, letting the registration through");
            return true;
        }
    }

    private sealed record SiteVerifyResponse(
        [property: JsonPropertyName("success")]     bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}

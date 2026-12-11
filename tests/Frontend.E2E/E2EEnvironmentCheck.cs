using System.Net;
using System.Text.Json;

namespace Svara.Frontend.E2E;

/// <summary>
/// Runs once before any test. Every browser context in a run shares one IP, so Identity's normal
/// per-IP limits (10 sign-in page hits and 5 token requests a minute) would throttle the suite
/// into confusing mid-test "Твърде много опити" failures — fail fast with the fix instead.
/// Both limits are raised by the same compose overlay, so probing the cheaper one is enough:
/// the sign-in page is a plain GET that creates nothing.
/// </summary>
[SetUpFixture]
public sealed class E2EEnvironmentCheck
{
    [OneTimeSetUp]
    public async Task Identity_Runs_With_E2E_Rate_Limits()
    {
        using var http = new HttpClient();
        for (var i = 0; i < 11; i++)
        {
            using var response = await http.GetAsync($"{PlaywrightSettings.IdentityUrl}/account/sign-in");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                Assert.Fail(
                    "Identity is running with its normal login rate limits, which the E2E suite exceeds. Start it with:\n" +
                    "  docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d identity\n" +
                    "then restart the frontend (its nginx caches Identity's old address): docker restart svara-frontend\n" +
                    "Any later 'docker compose up' without the second file silently reverts it.");
        }
    }

    /// <summary>
    /// The suite needs empty house tables and plays hands between its own guests; house bots
    /// (Svara.Bots) sitting at three of the five house tables break both, intermittently.
    /// </summary>
    [OneTimeSetUp]
    public async Task No_House_Bots_Are_Seated()
    {
        using var http = new HttpClient();
        using var tokenResponse = await http.PostAsync($"{PlaywrightSettings.IdentityUrl}/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:svara:params:oauth:grant-type:guest",
                ["client_id"]  = "svara-spa",
                ["scope"]      = "openid game",
            }));
        tokenResponse.EnsureSuccessStatusCode();
        using var token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync());

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{PlaywrightSettings.GameUrl}/tables");
        request.Headers.Authorization = new("Bearer", token.RootElement.GetProperty("access_token").GetString());
        using var tablesResponse = await http.SendAsync(request);
        tablesResponse.EnsureSuccessStatusCode();
        using var tables = JsonDocument.Parse(await tablesResponse.Content.ReadAsStringAsync());

        var withBots = tables.RootElement.EnumerateArray()
            .Where(t => t.TryGetProperty("botsSeated", out var bots) && bots.GetInt32() > 0)
            .Select(t => t.GetProperty("name").GetString())
            .ToList();
        if (withBots.Count > 0)
            Assert.Fail(
                $"House bots are seated at {string.Join(", ", withBots)}; the suite needs them off. Start the stack with:\n" +
                "  docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d identity game bots\n" +
                "then restart the frontend: docker restart svara-frontend");
    }
}

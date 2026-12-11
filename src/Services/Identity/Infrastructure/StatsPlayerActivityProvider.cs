using Svara.Identity.Application;

namespace Svara.Identity.Infrastructure;

internal sealed class StatsPlayerActivityProvider : IPlayerActivityProvider
{
    private readonly HttpClient _http;

    public StatsPlayerActivityProvider(HttpClient http) => _http = http;

    public async Task<int> GetRoundsPlayedAsync(Guid playerId, DateTimeOffset since, CancellationToken ct)
    {
        // The "O" format includes a "+00:00" UTC offset — unescaped, the "+" is decoded as a
        // space by query-string parsing on the other end, which then fails to bind at all.
        var sinceParam = Uri.EscapeDataString(since.ToString("O"));
        var url        = $"api/internal/players/{playerId}/rounds-count?since={sinceParam}";
        var response   = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(ct);
    }
}

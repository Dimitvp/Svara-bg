using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Services;

namespace Svara.Admin.Infrastructure.Http;

public sealed class IdentityAdminClient : IIdentityAdminClient
{
    // Identity's controllers serialize with ASP.NET Core's default camelCase policy; System.Text.Json
    // deserialization is case-sensitive by default, so this is required or every property comes back null.
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;

    public IdentityAdminClient(HttpClient http) => _http = http;

    public async Task<PagedResult<PlayerEntry>> ListPlayersAsync(
        int page, int size, string? search, CancellationToken ct)
    {
        var query = $"api/internal/admin/users?page={page}&size={size}"
            + (string.IsNullOrEmpty(search) ? "" : $"&search={Uri.EscapeDataString(search)}");

        var result = await _http.GetFromJsonAsync<PagedResult<PlayerEntry>>(query, JsonOptions, ct);
        return result ?? new PagedResult<PlayerEntry>([], 0, page, size);
    }

    public async Task<PlayerDetail?> GetPlayerAsync(string userId, CancellationToken ct)
    {
        var response = await _http.GetAsync($"api/internal/admin/users/{Uri.EscapeDataString(userId)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PlayerDetail>(JsonOptions, ct);
    }

    public async Task<PlayerActionResult> BanUserAsync(
        string userId, int? durationDays, string reason, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(
            $"api/internal/admin/users/{Uri.EscapeDataString(userId)}/ban", new { durationDays, reason }, ct);
        return ToResult(response);
    }

    public async Task<PlayerActionResult> UnbanUserAsync(string userId, string reason, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(
            $"api/internal/admin/users/{Uri.EscapeDataString(userId)}/unban", new { reason }, ct);
        return ToResult(response);
    }

    public async Task<PlayerActionResult> AdjustChipsAsync(
        string userId, decimal delta, string reason, CancellationToken ct)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Patch, $"api/internal/admin/users/{Uri.EscapeDataString(userId)}/chips")
        {
            Content = JsonContent.Create(new { delta, reason }),
        };
        var response = await _http.SendAsync(request, ct);
        return ToResult(response);
    }

    private static PlayerActionResult ToResult(HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.NoContent or HttpStatusCode.OK => PlayerActionResult.Success,
        HttpStatusCode.NotFound                       => PlayerActionResult.NotFound,
        HttpStatusCode.BadRequest                     => PlayerActionResult.InvalidInput,
        _ => throw new HttpRequestException(
            $"Identity internal admin API returned unexpected status {(int)response.StatusCode}."),
    };
}

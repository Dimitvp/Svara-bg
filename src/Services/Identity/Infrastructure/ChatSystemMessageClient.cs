using System.Net.Http.Json;
using Svara.Identity.Application;

namespace Svara.Identity.Infrastructure;

internal sealed class ChatSystemMessageClient : ISystemMessageSender
{
    private readonly HttpClient _http;

    public ChatSystemMessageClient(HttpClient http) => _http = http;

    public async Task SendAsync(string userId, string content, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(
            "api/internal/system-messages", new { toUserId = userId, content }, ct);
        response.EnsureSuccessStatusCode();
    }
}

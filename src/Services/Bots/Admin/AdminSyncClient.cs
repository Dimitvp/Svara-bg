using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Svara.Bots.Admin;

/// <summary>What the bots report to the admin panel about one of their tables.</summary>
internal sealed record BotTableReport(string TableName, int Capacity, int HumansSeated, int BotsSeated);

/// <summary>The most bots an admin allows at a table (0 = off).</summary>
internal sealed record BotTableLimit(string TableName, int MaxBots);

/// <summary>
/// Reports the bots' tables to Svara.Admin and gets back the admins' limits
/// (<c>POST /internal/bots/sync</c>, X-Internal-Key). Optional: see <see cref="BotOptions.AdminSyncEnabled"/>.
/// </summary>
internal sealed class AdminSyncClient(HttpClient http, IOptions<BotOptions> options)
{
    public async Task<IReadOnlyList<BotTableLimit>> SyncAsync(IReadOnlyList<BotTableReport> tables, CancellationToken ct)
    {
        var bots = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(bots.AdminUrl!), "/internal/bots/sync"))
        {
            Content = JsonContent.Create(new SyncRequest(tables)),
        };
        request.Headers.Add("X-Internal-Key", bots.AdminInternalKey);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SyncResponse>(ct))?.Tables ?? [];
    }

    private sealed record SyncRequest(IReadOnlyList<BotTableReport> Tables);
    private sealed record SyncResponse(IReadOnlyList<BotTableLimit> Tables);
}

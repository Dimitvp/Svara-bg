using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Svara.Bots.Game;

/// <summary>Reads Game's table list: to find a table by name (its id changes on every Game start),
/// and to see how many people sit at each.</summary>
internal sealed class GameLobbyClient(HttpClient http, IOptions<BotOptions> options)
{
    public async Task<IReadOnlyList<TableSummary>> GetTablesAsync(string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(options.Value.GameUrl!), "/tables"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<TableSummary>>(ct) ?? [];
    }

    internal static TableSummary? PickHouseTable(IEnumerable<TableSummary> tables, string name) =>
        tables.FirstOrDefault(t => t.IsHouseTable && string.Equals(t.Name, name, StringComparison.Ordinal));

    /// <summary>A table the bots created: players may give theirs the same name, so the creator must match too.</summary>
    internal static TableSummary? PickCreatedTable(IEnumerable<TableSummary> tables, string name, string creator) =>
        tables.FirstOrDefault(t => !t.IsHouseTable
            && string.Equals(t.Name, name, StringComparison.Ordinal)
            && string.Equals(t.CreatorName, creator, StringComparison.OrdinalIgnoreCase));
}

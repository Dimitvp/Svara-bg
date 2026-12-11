using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Svara.Chat.Application.Services;

namespace Svara.Chat.Infrastructure.Services;

/// <summary>
/// Reads GET /api/internal/tables/{tableId}/participants on the Game service (X-Internal-Key,
/// set on the HttpClient). Successful answers are cached for <see cref="CacheFor"/> so a busy
/// table chat costs one Game call per couple of seconds, not one per message.
/// </summary>
public sealed class GameTableParticipantsClient : ITableParticipantsProvider
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(2);
    private static readonly IReadOnlySet<string> Nobody = new HashSet<string>();

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GameTableParticipantsClient> _logger;

    public GameTableParticipantsClient(HttpClient http, IMemoryCache cache, ILogger<GameTableParticipantsClient> logger)
    {
        _http   = http;
        _cache  = cache;
        _logger = logger;
    }

    public async Task<IReadOnlySet<string>> GetParticipantsAsync(Guid tableId, bool fresh = false, CancellationToken ct = default)
    {
        var cacheKey = $"table-participants:{tableId}";
        if (!fresh && _cache.TryGetValue(cacheKey, out IReadOnlySet<string>? cached) && cached is not null)
            return cached;

        try
        {
            using var response = await _http.GetAsync($"api/internal/tables/{tableId}/participants", ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return Nobody;
            response.EnsureSuccessStatusCode();

            var body = await response.Content.ReadFromJsonAsync<ParticipantsResponse>(ct);
            IReadOnlySet<string> participants = new HashSet<string>(body?.PlayerIds ?? [], StringComparer.OrdinalIgnoreCase);
            _cache.Set(cacheKey, participants, CacheFor);
            return participants;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // Failures are not cached: the next call asks Game again.
            _logger.LogWarning(ex, "Could not read the participants of table {TableId} from Game; table chat denied", tableId);
            return Nobody;
        }
    }

    private sealed record ParticipantsResponse(IReadOnlyList<string> PlayerIds);
}

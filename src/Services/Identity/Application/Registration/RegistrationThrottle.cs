using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Svara.Identity.Application.Registration;

/// <summary>
/// Counts accounts created per IP address in the last hour. Only successful registrations count,
/// so a real person who retries after "username taken" is never locked out by their own typos.
/// In-memory is enough: Identity runs as a single instance.
/// </summary>
public sealed class RegistrationThrottle
{
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private readonly IMemoryCache _cache;
    private readonly int _maxPerWindow;
    private readonly Lock _gate = new();

    public RegistrationThrottle(IMemoryCache cache, IOptions<RegistrationProtectionOptions> options)
    {
        _cache        = cache;
        _maxPerWindow = options.Value.MaxRegistrationsPerIpPerHour;
    }

    public bool IsExhausted(string ip) =>
        _cache.TryGetValue(Key(ip), out Counter? counter) && counter!.Count >= _maxPerWindow;

    public void RecordRegistration(string ip)
    {
        lock (_gate)
        {
            var counter = _cache.GetOrCreate(Key(ip), entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = Window;
                return new Counter();
            })!;
            counter.Count++;
        }
    }

    private static string Key(string ip) => $"registrations:{ip}";

    private sealed class Counter
    {
        public int Count { get; set; }
    }
}

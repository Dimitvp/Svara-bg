using Microsoft.Extensions.Options;

namespace Svara.Bots.Auth;

/// <summary>
/// Spaces out every token request this service makes: Identity allows 5 per minute per IP on
/// <c>/connect/token</c>, and all bots share one IP. One request at a time, at least
/// <see cref="BotOptions.LoginInterval"/> apart, and a longer pause after a 429.
/// </summary>
internal sealed class LoginThrottle(IOptions<BotOptions> options, TimeProvider time)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _nextAllowed = DateTimeOffset.MinValue;

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _nextAllowed - time.GetUtcNow();
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, time, ct);

            try
            {
                return await request(ct);
            }
            finally
            {
                PushNextAllowed(time.GetUtcNow() + options.Value.LoginInterval);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>After a 429: nobody asks again before Identity's one-minute window has passed.</summary>
    public void BackOff(TimeSpan pause) => PushNextAllowed(time.GetUtcNow() + pause);

    private void PushNextAllowed(DateTimeOffset candidate)
    {
        if (candidate > _nextAllowed) _nextAllowed = candidate;
    }
}

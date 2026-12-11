using System.Collections.Concurrent;

namespace Svara.Bots.Auth;

/// <summary>Identity refused the bot's credentials: a configuration problem, not a transient one.</summary>
internal sealed class BotLoginRejectedException(string account, string? error)
    : Exception($"Identity refused bot account {account}: {error}");

/// <summary>
/// Hands out a valid token per bot account, asking Identity again only when the cached one is
/// about to expire — every request counts against Identity's per-IP limit.
/// </summary>
internal sealed class BotAuthenticator(
    BotTokenClient client,
    LoginThrottle throttle,
    TimeProvider time,
    ILogger<BotAuthenticator> logger)
{
    // Renew this long before expiry, so a SignalR reconnect never presents a token that dies mid-handshake.
    internal static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(2);

    // Identity's /connect/token limiter uses a one-minute fixed window.
    internal static readonly TimeSpan RateLimitPause = TimeSpan.FromSeconds(61);

    private readonly ConcurrentDictionary<string, BotToken>      _tokens = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks  = new();

    public async Task<BotToken> GetTokenAsync(string account, CancellationToken ct)
    {
        if (IsFresh(account, out var cached)) return cached;

        var gate = _locks.GetOrAdd(account, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (IsFresh(account, out cached)) return cached;

            while (true)
            {
                var response = await throttle.RunAsync(token => client.RequestAsync(account, token), ct);
                switch (response.Outcome)
                {
                    case TokenOutcome.Issued:
                        _tokens[account] = response.Token!;
                        logger.LogInformation("Bot {Account} signed in (player {PlayerId}).", account, response.Token!.PlayerId);
                        return response.Token!;

                    case TokenOutcome.RateLimited:
                        logger.LogWarning("Token request for bot {Account} was rate-limited; pausing sign-ins.", account);
                        throttle.BackOff(RateLimitPause);
                        continue;

                    case TokenOutcome.Rejected:
                        throw new BotLoginRejectedException(account, response.Error);

                    default:
                        throw new HttpRequestException($"Identity unavailable for bot {account}: {response.Error}");
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private bool IsFresh(string account, out BotToken token)
    {
        if (_tokens.TryGetValue(account, out token!) && token.ExpiresAt - time.GetUtcNow() > RenewBefore)
            return true;
        token = null!;
        return false;
    }
}

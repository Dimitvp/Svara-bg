using Svara.Game.Application.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Tests;

public sealed class SpyChipsService : IIdentityChipsService
{
    private readonly List<(PlayerId PlayerId, decimal Delta)> _calls = [];
    private readonly List<(PlayerId PlayerId, decimal Amount, string Reason)> _debitCalls = [];
    private readonly Dictionary<PlayerId, ChipDebitResult> _debitResultOverrides = new();
    private readonly object _lock = new();

    /// <summary>Result returned by <see cref="TryDebitAsync"/> for a player with no override set.</summary>
    public ChipDebitResult DefaultDebitResult { get; set; } = ChipDebitResult.Success;

    public IReadOnlyList<(PlayerId PlayerId, decimal Delta)> Calls
    {
        get { lock (_lock) { return _calls.ToList(); } }
    }

    public IReadOnlyList<(PlayerId PlayerId, decimal Amount, string Reason)> DebitCalls
    {
        get { lock (_lock) { return _debitCalls.ToList(); } }
    }

    public void Clear() { lock (_lock) { _calls.Clear(); _debitCalls.Clear(); _debitResultOverrides.Clear(); } }

    /// <summary>Forces the next (and subsequent) TryDebitAsync calls for this player to return
    /// <paramref name="result"/>, e.g. to simulate insufficient balance or Identity being down.</summary>
    public void SetDebitResult(PlayerId playerId, ChipDebitResult result)
    {
        lock (_lock) { _debitResultOverrides[playerId] = result; }
    }

    /// <summary>Makes AddChipsAsync report failure (Identity down) — nothing is recorded as credited.</summary>
    public bool FailCredits { get; set; }

    /// <summary>Players Identity no longer knows (404) — nothing is recorded as credited for them.</summary>
    public HashSet<PlayerId> MissingPlayers { get; } = [];

    /// <summary>How many credits were attempted, successful or not.</summary>
    public int CreditAttempts { get; private set; }

    public Task<ChipCreditResult> AddChipsAsync(PlayerId playerId, decimal delta, CancellationToken ct = default)
    {
        // Mirrors a real HttpClient call, which would observe an already-cancelled token —
        // used to prove BuyInService never forwards its caller's token to this method.
        ct.ThrowIfCancellationRequested();
        lock (_lock)
        {
            CreditAttempts++;
            if (FailCredits) return Task.FromResult(ChipCreditResult.Failed);
            if (MissingPlayers.Contains(playerId)) return Task.FromResult(ChipCreditResult.PlayerNotFound);
            _calls.Add((playerId, delta));
        }
        return Task.FromResult(ChipCreditResult.Credited);
    }

    public Task<decimal?> GetChipsAsync(PlayerId playerId, CancellationToken ct = default)
        => Task.FromResult<decimal?>(null);

    public Task<ChipDebitResult> TryDebitAsync(PlayerId playerId, decimal amount, string reason, CancellationToken ct = default)
    {
        // See AddChipsAsync above — same rationale.
        ct.ThrowIfCancellationRequested();
        lock (_lock)
        {
            _debitCalls.Add((playerId, amount, reason));
            var result = _debitResultOverrides.TryGetValue(playerId, out var overridden)
                ? overridden
                : DefaultDebitResult;
            return Task.FromResult(result);
        }
    }
}

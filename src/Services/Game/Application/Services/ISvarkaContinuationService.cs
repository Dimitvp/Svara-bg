using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>
/// Continues a table's Svarka: the tied players stay free, registered joiners pay the entry fee,
/// fresh cards are dealt. The one code path for both a tied player's "Продължи сварката" and the
/// server-side timeout (<see cref="ISvarkaTimeoutService"/>) — who may trigger it is the caller's
/// concern.
/// </summary>
public interface ISvarkaContinuationService
{
    /// <summary>
    /// Continues the Svarka whose round is <paramref name="svarkaRound"/>. Returns false, and
    /// changes nothing, when that Svarka is no longer the table's current one — it was already
    /// continued, or the round or table ended. Continuations of one table never run concurrently,
    /// so registered joiners are charged exactly once.
    /// </summary>
    /// <exception cref="InvalidOperationException">The domain refused the continuation.</exception>
    Task<bool> ContinueAsync(Table table, Round svarkaRound, IReadOnlyList<PlayerId> extraJoiners, CancellationToken ct = default);
}

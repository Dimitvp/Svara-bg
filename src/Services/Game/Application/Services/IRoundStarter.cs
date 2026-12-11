using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

/// <summary>Starts a new round at a table: antes, the deal, and the first broadcast.</summary>
public interface IRoundStarter
{
    /// <param name="sittingOut">
    /// Players who declined (or never responded to) a start-round vote — they stay seated
    /// but sit out this round only. Null/empty means everyone who isn't broke plays.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// Fewer than two players can afford the ante, or the table cannot start a round now.
    /// The message is player-facing.
    /// </exception>
    Task StartAsync(Table table, IReadOnlyCollection<PlayerId>? sittingOut = null, CancellationToken ct = default);
}

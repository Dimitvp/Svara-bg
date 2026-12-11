using Svara.Game.Domain.Aggregates;

namespace Svara.Game.Application.Services;

/// <summary>
/// Arms a server-side backstop timer for whoever's turn it currently is to place a blind or
/// normal bet. This exists because the visual 30-second countdown in the client is purely
/// local — only the acting player's own browser runs it, and only that browser's own click
/// (or its own local timeout) ever tells the server to move on. A frozen tab, a backgrounded
/// mobile browser (heavily throttled JS timers), or a socket that hasn't yet hit the disconnect
/// grace period can leave that countdown never firing, and since no other client is watching a
/// clock for someone else's turn, the whole table then waits forever. <see cref="Sync"/> is the
/// single point that keeps a real, server-owned deadline attached to the current actor
/// regardless of what their own client does.
/// </summary>
public interface ITurnTimeoutService
{
    /// <summary>
    /// Re-evaluates whose turn it is (if anyone) and arms or disarms the backstop timer to
    /// match. Call this after every table-state broadcast — it is a no-op unless the current
    /// actor or phase actually changed, so it never resets a still-ticking clock.
    /// </summary>
    void Sync(Table table);
}

namespace Svara.Game;

/// <summary>
/// Centralised tunable limits for the Game service, so the same value is never duplicated
/// across the hub, filters, and background services.
/// </summary>
internal static class GameLimits
{
    /// <summary>Hard cap on chips a player may bring to a single seat (buy-in).</summary>
    public const decimal MaxChipsPerBuyIn = 1_000_000m;

    /// <summary>Maximum number of open (non-house) tables a single player may own at once.</summary>
    public const int MaxOpenTablesPerPlayer = 3;

    /// <summary>
    /// Seconds a disconnected player's seat is held before it is folded/removed. Mirrored by
    /// SEAT_GRACE_MS in the frontend's game-hub reconnect policy — change both together.
    /// </summary>
    public const int DisconnectGracePeriodSeconds = 30;

    /// <summary>Seconds players have to choose whether to reveal their cards after a round.</summary>
    public const int RevealChoiceTimeoutSeconds = 10;

    /// <summary>
    /// Seconds a non-tied seated player has to decide whether to buy into an active Svarka
    /// before their invite window closes. Sent to the client in the "SvarkaJoinWindow"
    /// message and mirrored by the tied player's own "ready to continue" countdown
    /// (see betting-hud.ts's SVARKA_JOIN_TIMEOUT_SECONDS) so both sides show the same wait.
    /// </summary>
    public const int SvarkaJoinTimeoutSeconds = 15;

    /// <summary>
    /// Seconds after a Svarka starts until the server continues it itself if no tied player has:
    /// the join window, plus time for a tied player to press "Продължи сварката".
    /// </summary>
    public const int SvarkaAutoContinueSeconds = SvarkaJoinTimeoutSeconds + 15;

    /// <summary>
    /// Seconds funded players have to respond to a start-round request before the round
    /// starts anyway with whoever already said yes (0-chip players are never asked and
    /// never count toward this; a non-response is treated the same as "no" — they sit
    /// out this round only and are asked again next time).
    /// </summary>
    public const int StartVoteTimeoutSeconds = 30;

    /// <summary>
    /// Seconds the server waits for the current actor's blind/normal-bet decision before
    /// applying the default action (skip blind / fold) on their behalf. Matches the client's
    /// own 30-second visual countdown — this is only a backstop for a client that never fires
    /// (frozen tab, backgrounded mobile browser, dropped socket that hasn't hit the disconnect
    /// grace period yet). Without it, an unresponsive-but-still-connected player can stall the
    /// whole table forever, since only the acting player's own client ever runs a countdown.
    /// Being equal (not longer) means a genuine action submitted right at the wire can very
    /// rarely lose the race and get rejected as "not your turn" — TurnTimeoutHandler's own
    /// re-validation and Round's phase/actor guards make that a clean no-op/error either way,
    /// never a corrupted state.
    /// </summary>
    public const int TurnActionTimeoutSeconds = 30;

    /// <summary>
    /// How long a graceful shutdown waits for Identity to confirm the seated players' payouts.
    /// Must fit in the host's shutdown timeout (<see cref="HostShutdownTimeout"/>), which in turn
    /// must fit in docker-compose's stop_grace_period (30 s) for game, or Docker kills the process
    /// mid-payout — nothing is lost then (the seat escrow pays it at the next start), only delayed.
    /// </summary>
    public static readonly TimeSpan ShutdownSettlementTimeout = TimeSpan.FromSeconds(15);

    public static readonly TimeSpan HostShutdownTimeout = TimeSpan.FromSeconds(25);

    /// <summary>How often a start retries paying out seats a crashed process left, until all are paid.</summary>
    public static readonly TimeSpan OrphanedEscrowRetryInterval = TimeSpan.FromSeconds(30);

    /// <summary>Longest table name a creator may choose. Mirrors the lobby form's maxlength.</summary>
    public const int TableNameMaxLength = 40;

    /// <summary>Longest table password a creator may choose. Mirrors the lobby form's maxlength.</summary>
    public const int TablePasswordMaxLength = 64;

    /// <summary>Per-connection SignalR invocation budget within <see cref="RateLimitWindowSeconds"/>.</summary>
    public const int HubInvocationsPerWindow = 20;

    /// <summary>Length of the SignalR rate-limit window.</summary>
    public const int RateLimitWindowSeconds = 1;
}

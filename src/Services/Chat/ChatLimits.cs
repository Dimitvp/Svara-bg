namespace Svara.Chat;

/// <summary>Tunable limits for the Chat service, kept in one place.</summary>
internal static class ChatLimits
{
    /// <summary>Per-connection SignalR invocation budget within <see cref="RateLimitWindow"/>.</summary>
    public const int HubInvocationsPerWindow = 10;

    /// <summary>Length of the SignalR rate-limit window.</summary>
    public static readonly TimeSpan RateLimitWindow = TimeSpan.FromSeconds(5);

    /// <summary>Longest table name a friend notification may carry. Mirrors Game's table-name limit.</summary>
    public const int TableNameMaxLength = 40;
}

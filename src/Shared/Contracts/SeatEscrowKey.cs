namespace Svara.Shared.Contracts;

/// <summary>
/// Redis key of a seated player's escrow: seat-escrow:{playerId}:{tableId}. Written and removed by
/// Game (one per seat, present exactly while the player sits at that table); read by Identity to
/// leave seated guests alone. One definition, so the two services can never disagree on it.
/// </summary>
public static class SeatEscrowKey
{
    public const string Prefix  = "seat-escrow:";
    public const string Pattern = Prefix + "*";

    public static string For(Guid playerId, Guid tableId) => $"{Prefix}{playerId}:{tableId}";

    public static bool TryParse(string key, out Guid playerId, out Guid tableId)
    {
        playerId = tableId = Guid.Empty;
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var parts = key[Prefix.Length..].Split(':');
        return parts.Length == 2 && Guid.TryParse(parts[0], out playerId) && Guid.TryParse(parts[1], out tableId);
    }
}

using System.Text;

namespace Svara.Stats.Application.Queries;

/// <summary>
/// Opaque keyset cursor for a player's round history: the <c>(OccurredAt, RoundId)</c> of the
/// last item on a page, base64-encoded so clients treat it as a token.
/// </summary>
/// <remarks>
/// The instant is stored as UTC ticks so the cursor points at the same moment whatever offset
/// the <see cref="DateTimeOffset"/> carried when it was encoded. Cursors issued before this was
/// UTC-based were always encoded from zero-offset values (Npgsql reads <c>timestamptz</c> as
/// UTC), so they decode to the same instant.
/// </remarks>
public readonly record struct HistoryCursor(DateTimeOffset OccurredAt, Guid RoundId)
{
    private const char Separator = '_';

    public string Encode() =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{OccurredAt.UtcTicks}{Separator}{RoundId}"));

    public static bool TryDecode(string? token, out HistoryCursor cursor)
    {
        cursor = default;
        if (string.IsNullOrEmpty(token)) return false;

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(token)).Split(Separator, 2);
            if (parts.Length != 2) return false;
            if (!long.TryParse(parts[0], out var utcTicks)) return false;
            if (utcTicks < DateTimeOffset.MinValue.UtcTicks || utcTicks > DateTimeOffset.MaxValue.UtcTicks) return false;
            if (!Guid.TryParse(parts[1], out var roundId)) return false;

            cursor = new HistoryCursor(new DateTimeOffset(utcTicks, TimeSpan.Zero), roundId);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

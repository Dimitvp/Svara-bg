using System.Text;

namespace Svara.Chat.Application.Helpers;

public static class ChatCursorHelper
{
    public static string Encode(DateTimeOffset sentAt, Guid id)
    {
        var raw = $"{sentAt.UtcTicks}_{id}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }

    public static bool TryDecode(string? cursor, out DateTimeOffset sentAt, out Guid id)
    {
        sentAt = default;
        id     = default;
        if (string.IsNullOrEmpty(cursor)) return false;
        try
        {
            var raw   = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = raw.Split('_', 2);
            if (parts.Length != 2) return false;
            if (!long.TryParse(parts[0], out var ticks)) return false;
            if (!Guid.TryParse(parts[1], out id)) return false;
            sentAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

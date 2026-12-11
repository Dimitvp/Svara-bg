namespace Svara.Identity.Application.Services;

/// <summary>
/// Deterministically assigns one of the bundled default avatars to a user who
/// hasn't (or can't) pick their own — used by both real registration and guest
/// session creation.
/// </summary>
public static class DefaultAvatarPicker
{
    public static string? Pick(string userId, string defaultsDirectory, string? requestedUrl = null)
    {
        if (!string.IsNullOrEmpty(requestedUrl))
        {
            if (!requestedUrl.StartsWith("/avatars/defaults/", StringComparison.OrdinalIgnoreCase))
                return null;

            var fileName = Path.GetFileName(requestedUrl);
            if (!string.IsNullOrEmpty(fileName)
                && File.Exists(Path.Combine(defaultsDirectory, fileName)))
                return requestedUrl;
        }

        var defaults = Directory.Exists(defaultsDirectory)
            ? Directory.EnumerateFiles(defaultsDirectory)
                       .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp")
                       .OrderBy(Path.GetFileName)
                       .ToArray()
            : [];

        if (defaults.Length == 0) return null;

        var index = (int)(StableHash(userId) % (uint)defaults.Length);
        return $"/avatars/defaults/{Path.GetFileName(defaults[index])}";
    }

    // BUG-4: string.GetHashCode() is randomised per process in .NET, so avatar assignment
    // would differ across restarts (and Math.Abs(int.MinValue) can throw). FNV-1a is a small,
    // stable, non-negative hash that gives a deterministic, evenly-distributed index.
    private static uint StableHash(string value)
    {
        const uint offsetBasis = 2166136261;
        const uint prime        = 16777619;
        var hash = offsetBasis;
        foreach (var c in value)
            hash = (hash ^ c) * prime;
        return hash;
    }
}

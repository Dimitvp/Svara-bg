namespace Svara.Identity.Data;

public sealed class UserProfile
{
    /// <summary>Chips granted to every new player on registration / first profile creation.</summary>
    public const decimal StartingChips = 1_000m;

    public string          UserId                { get; set; } = null!;
    public decimal         Chips                 { get; set; } = StartingChips;
    public string?         AvatarUrl             { get; set; }
    public int?            AvatarOffsetX         { get; set; }
    public int?            AvatarOffsetY         { get; set; }
    public int?            AvatarZoom            { get; set; }
    public DateTime?       LastUsernameChangedAt { get; set; }
    public DateTimeOffset  CreatedAt             { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Current daily streak day, 1-7. 0 means the streak has never been claimed.</summary>
    public int             StreakDay             { get; set; }

    /// <summary>Local (Europe/Sofia) calendar date the streak bonus was last claimed on.</summary>
    public DateOnly?       LastStreakClaimDate   { get; set; }

    public void SetAvatarPosition(int offsetX, int offsetY, int zoom)
    {
        if (zoom is < 100 or > 250)
            throw new ArgumentOutOfRangeException(nameof(zoom), "Zoom трябва да е между 100% и 250%.");
        AvatarOffsetX = offsetX;
        AvatarOffsetY = offsetY;
        AvatarZoom    = zoom;
    }
}

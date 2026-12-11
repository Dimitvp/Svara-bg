using Microsoft.AspNetCore.Identity;

namespace Svara.Identity.Data;

public class ApplicationUser : IdentityUser
{
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>True for a trial account created via the guest grant — restricted
    /// privileges and starting chips until upgraded to a full account.</summary>
    public bool IsGuest { get; set; }

    /// <summary>True for a house bot account (seeded from configuration, played by Svara.Bots).
    /// Signs in only through the bots client, never through the login page, and is shown
    /// at the table with a "Бот" badge.</summary>
    public bool IsBot { get; set; }
}

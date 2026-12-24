using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Svara.Identity.Data;

namespace Svara.Identity.Application.Services;

/// <summary>
/// Deletes abandoned guest accounts (GDPR-clean: a guest who never registers leaves no lingering
/// personal data) — but never one still sitting at a Game table: Game pays that guest's table chips
/// back when they leave, and a deleted account would make the chips vanish.
/// </summary>
public sealed class GuestAccountCleaner(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ISeatedPlayerLookup seatedPlayers,
    TimeProvider time,
    ILogger<GuestAccountCleaner> logger)
{
    /// <summary>
    /// How long a guest who stopped coming keeps their account and chips. Counted from their last
    /// visit: <see cref="GuestActivityHandler"/> renews LastLoginAt with every token refresh.
    /// </summary>
    public static readonly TimeSpan InactivityWindow = TimeSpan.FromDays(30);

    /// <summary>
    /// Returns how many guests were removed. Throws, removing nobody, if the seated players cannot
    /// be known — deleting a seated guest would lose their table chips.
    /// </summary>
    public async Task<int> RemoveStaleGuestsAsync(CancellationToken ct)
    {
        var seated = await seatedPlayers.GetSeatedPlayerIdsAsync(ct);
        var cutoff = time.GetUtcNow() - InactivityWindow;

        var staleGuests = await db.Users
            .Where(u => u.IsGuest && u.LastLoginAt < cutoff)
            .ToListAsync(ct);

        var removed = 0;
        foreach (var guest in staleGuests.Where(g => !seated.Contains(g.Id)))
        {
            await userManager.DeleteAsync(guest);
            removed++;
        }

        var kept = staleGuests.Count - removed;
        if (kept > 0)
            logger.LogInformation("Guest cleanup kept {Count} stale guest(s) who are seated at a table", kept);
        return removed;
    }
}

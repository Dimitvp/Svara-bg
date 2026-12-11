namespace Svara.Chat.Application.Services;

/// <summary>
/// Who may read and write a table's chat: the Game service's seated players (including those in
/// the disconnect grace period) and approved observers of that table.
/// </summary>
public interface ITableParticipantsProvider
{
    /// <summary>
    /// The participants' user ids. Empty — never an error — when the table does not exist or the
    /// Game service cannot be reached: table chat fails closed.
    /// </summary>
    /// <param name="fresh">Skip the short-lived cache (a cached list can predate a new seat).</param>
    Task<IReadOnlySet<string>> GetParticipantsAsync(Guid tableId, bool fresh = false, CancellationToken ct = default);
}

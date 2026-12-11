namespace Svara.Identity.Application;

/// <summary>
/// Notifies a player of something that happened to their account (a ban, a chip adjustment) via a
/// system message in their existing Chat inbox — the same place they see messages from friends.
/// Best-effort: a failure here must never fail the admin action itself, since the ban/chip change
/// already happened and is the thing that actually matters.
/// </summary>
public interface ISystemMessageSender
{
    Task SendAsync(string userId, string content, CancellationToken ct);
}

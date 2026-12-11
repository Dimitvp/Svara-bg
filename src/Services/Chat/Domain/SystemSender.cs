namespace Svara.Chat.Domain;

/// <summary>
/// Reserved sender identity for system-generated notifications (e.g. an admin action affecting the
/// recipient) that don't correspond to a real player account. No ApplicationUser row needs to exist
/// for this id — DirectMessage.FromUserId/FromUserName are plain denormalized strings, not a
/// foreign key, so this "just works" as a message sender.
/// </summary>
public static class SystemSender
{
    public const string UserId = "system";
    public const string DisplayName = "Администрация";
}

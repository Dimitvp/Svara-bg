namespace Svara.Chat.Application.Dtos;

public sealed class ConversationSummary
{
    public string          OtherUserId   { get; init; } = "";
    public string          OtherUserName { get; init; } = "";
    public string          LastMessage   { get; init; } = "";
    public DateTimeOffset  LastMessageAt { get; init; }
    public int             UnreadCount   { get; init; }
}

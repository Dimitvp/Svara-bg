namespace Svara.Chat.Application.Dtos;

public sealed class GlobalChatMessage
{
    public Guid           MessageId  { get; init; }
    public string         SenderId   { get; init; } = "";
    public string         SenderName { get; init; } = "";
    public string         Content    { get; init; } = "";
    public DateTimeOffset SentAt     { get; init; }
    public ChatChannel    Channel    { get; init; }
}

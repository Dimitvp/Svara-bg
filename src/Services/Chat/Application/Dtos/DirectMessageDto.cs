namespace Svara.Chat.Application.Dtos;

public sealed class DirectMessageDto
{
    public Guid           MessageId    { get; init; }
    public string         FromUserId   { get; init; } = "";
    public string         FromUserName { get; init; } = "";
    public string         ToUserId     { get; init; } = "";
    public string         Content      { get; init; } = "";
    public DateTimeOffset SentAt       { get; init; }
    public bool           IsRead       { get; init; }
}

namespace Svara.Chat.Application.Dtos;

public sealed class SendSystemMessageRequest
{
    public required string ToUserId { get; init; }
    public required string Content { get; init; }
}

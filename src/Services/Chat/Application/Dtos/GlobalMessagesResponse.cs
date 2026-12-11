namespace Svara.Chat.Application.Dtos;

public sealed class GlobalMessagesResponse
{
    public IReadOnlyList<GlobalChatMessage> Messages { get; init; } = [];
}

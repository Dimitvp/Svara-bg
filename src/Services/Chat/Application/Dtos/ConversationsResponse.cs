namespace Svara.Chat.Application.Dtos;

public sealed class ConversationsResponse
{
    public IReadOnlyList<ConversationSummary> Conversations { get; init; } = [];
}

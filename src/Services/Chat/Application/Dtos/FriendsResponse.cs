namespace Svara.Chat.Application.Dtos;

public sealed class FriendsResponse
{
    public IReadOnlyList<FriendDto> Friends { get; init; } = [];
}

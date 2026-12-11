namespace Svara.Chat.Application.Dtos;

public sealed class FriendRequestsResponse
{
    public IReadOnlyList<FriendRequestDto> Requests { get; init; } = [];
}

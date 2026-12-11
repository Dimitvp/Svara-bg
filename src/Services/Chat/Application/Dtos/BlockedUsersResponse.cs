namespace Svara.Chat.Application.Dtos;

public sealed class BlockedUsersResponse
{
    public required IReadOnlyList<BlockedUserDto> BlockedUsers { get; init; }
}

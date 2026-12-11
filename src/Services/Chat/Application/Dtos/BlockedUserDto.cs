namespace Svara.Chat.Application.Dtos;

public sealed class BlockedUserDto
{
    public required string          BlockedUserId { get; init; }
    public required DateTimeOffset  CreatedAt     { get; init; }
}

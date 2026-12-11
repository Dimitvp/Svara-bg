namespace Svara.Chat.Application.Dtos;

public sealed record FriendDto(
    string FriendId,
    string FriendName,
    bool   IsOnline);

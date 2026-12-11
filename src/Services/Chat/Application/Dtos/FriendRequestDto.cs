namespace Svara.Chat.Application.Dtos;

public sealed record FriendRequestDto(
    Guid            RequestId,
    string          RequesterId,
    string          RequesterName,
    DateTimeOffset  SentAt);

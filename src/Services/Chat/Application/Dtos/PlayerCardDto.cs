namespace Svara.Chat.Application.Dtos;

public sealed record PlayerCardDto(
    string  UserId,
    string  DisplayName,
    bool    IsOnline,
    string  FriendshipStatus,
    string? FriendRequestId,
    decimal NetChips,
    int     TotalWins,
    int     TotalRounds);

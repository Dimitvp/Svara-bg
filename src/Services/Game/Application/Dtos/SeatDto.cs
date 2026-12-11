using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;

namespace Svara.Game.Application.Dtos;

public sealed record SeatDto(
    string  PlayerId,
    string  DisplayName,
    string? AvatarUrl,
    int?    AvatarOffsetX,
    int?    AvatarOffsetY,
    int?    AvatarZoom,
    int     Position,
    decimal Chips,
    decimal ChipsWagered,
    string  Status,
    bool    HasHand,
    IReadOnlyList<CardDto>? RevealedCards,
    bool    IsBlind,
    decimal BlindBetAmount,
    // Whole seconds left before a disconnected player's seat is released; null while connected.
    int?    DisconnectGraceSecondsRemaining,
    bool    IsBot)
{
    public static SeatDto From(Seat seat) => From(seat, DateTimeOffset.UtcNow);

    public static SeatDto From(Seat seat, DateTimeOffset now) => new(
        seat.PlayerId.Value.ToString(),
        seat.DisplayName,
        seat.AvatarUrl,
        seat.AvatarOffsetX,
        seat.AvatarOffsetY,
        seat.AvatarZoom,
        seat.Position,
        seat.Chips,
        seat.ChipsWagered,
        seat.Status.ToString(),
        seat.Hand is not null,
        (seat.Status == SeatStatus.Light || (seat.CardsRevealed && seat.Status != SeatStatus.Folded))
            && seat.Hand is not null
            ? seat.Hand.Select(CardDto.From).ToList()
            : null,
        seat.IsBlind,
        seat.BlindBetAmount,
        seat.DisconnectGraceRemaining(TimeSpan.FromSeconds(GameLimits.DisconnectGracePeriodSeconds), now) is { } remaining
            ? (int)Math.Ceiling(remaining.TotalSeconds)
            : null,
        seat.IsBot);
}

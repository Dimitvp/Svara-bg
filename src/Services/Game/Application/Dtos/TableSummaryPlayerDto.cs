using Svara.Game.Domain.Entities;

namespace Svara.Game.Application.Dtos;

/// <summary>
/// A seated player as shown on a lobby table card. Public information only: never the hand or
/// anything else about the round in play.
/// </summary>
public sealed record TableSummaryPlayerDto(
    string  PlayerId,
    string  DisplayName,
    bool    IsBot,
    decimal Chips,
    string? AvatarUrl,
    int?    AvatarOffsetX,
    int?    AvatarOffsetY,
    int?    AvatarZoom)
{
    public static TableSummaryPlayerDto From(Seat seat) => new(
        seat.PlayerId.Value.ToString(),
        seat.DisplayName,
        seat.IsBot,
        seat.Chips,
        seat.AvatarUrl,
        seat.AvatarOffsetX,
        seat.AvatarOffsetY,
        seat.AvatarZoom);
}

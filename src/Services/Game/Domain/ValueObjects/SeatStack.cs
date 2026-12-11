using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.ValueObjects;

/// <summary>Chips owed to a player: a seat's stack if they left now, or their share of a voided pot.</summary>
public sealed record SeatStack(PlayerId PlayerId, decimal Amount);

using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Dtos;

public sealed record CardDto(string Suit, string Rank)
{
    public static CardDto From(Card card) => new(card.Suit.ToString(), card.Rank.ToString());
}

using Svara.Game.Domain.Entities;

namespace Svara.Game.Application.Dtos;

public sealed record ObserverDto(string PlayerId, string DisplayName, string? AvatarUrl, bool IsApproved)
{
    public static ObserverDto From(TableObserver observer) =>
        new(observer.PlayerId.Value.ToString(), observer.DisplayName, observer.AvatarUrl, observer.IsApproved);
}

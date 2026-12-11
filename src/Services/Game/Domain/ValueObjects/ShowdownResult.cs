using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.ValueObjects;

public sealed class ShowdownResult
{
    public IReadOnlyList<PlayerId> Winners { get; }
    public HandCombination WinningHand { get; }
    public bool IsSvarka => Winners.Count > 1;

    public ShowdownResult(IReadOnlyList<PlayerId> winners, HandCombination winningHand)
    {
        if (winners.Count == 0)
            throw new ArgumentException("Showdown must have at least one winner.", nameof(winners));

        Winners     = winners;
        WinningHand = winningHand;
    }
}

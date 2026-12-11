using Microsoft.AspNetCore.SignalR.Client;

namespace Svara.Bots.Play;

/// <summary>What a bot can do at its table — the GameHub methods, behind an interface so the
/// agent's timing and decisions can be tested without a server.</summary>
internal interface ITableActions
{
    Task PerformAsync(BotAction action, CancellationToken ct);
    Task RequestStartRoundAsync(CancellationToken ct);
    Task VoteStartRoundAsync(bool accept, CancellationToken ct);
    Task FinalizeStartRoundAsync(CancellationToken ct);
    Task RegisterSvarkaJoinAsync(bool join, CancellationToken ct);
    Task ContinueSvarkaAsync(CancellationToken ct);
}

internal sealed class HubTableActions(HubConnection connection, string tableId) : ITableActions
{
    public Task PerformAsync(BotAction action, CancellationToken ct) => action switch
    {
        BotAction.Blind blind   => connection.InvokeAsync("PlaceBlindBet", tableId, blind.Amount, ct),
        BotAction.EndBlind      => connection.InvokeAsync("EndBlindBetting", tableId, ct),
        BotAction.Fold          => connection.InvokeAsync("PlaceBet", tableId, "Fold", 0m, ct),
        BotAction.Call          => connection.InvokeAsync("PlaceBet", tableId, "Call", 0m, ct),
        BotAction.Raise raise   => connection.InvokeAsync("PlaceBet", tableId, "Raise", raise.Amount, ct),
        BotAction.DeclareLight  => connection.InvokeAsync("DeclareLightBet", tableId, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    public Task RequestStartRoundAsync(CancellationToken ct) =>
        connection.InvokeAsync("RequestStartRound", tableId, ct);

    public Task VoteStartRoundAsync(bool accept, CancellationToken ct) =>
        connection.InvokeAsync("VoteStartRound", tableId, accept, ct);

    public Task FinalizeStartRoundAsync(CancellationToken ct) =>
        connection.InvokeAsync("FinalizeStartRound", tableId, ct);

    public Task RegisterSvarkaJoinAsync(bool join, CancellationToken ct) =>
        connection.InvokeAsync("RegisterSvarkaJoin", tableId, join, ct);

    public Task ContinueSvarkaAsync(CancellationToken ct) =>
        connection.InvokeAsync("ContinueSvarka", tableId, Array.Empty<string>(), ct);
}

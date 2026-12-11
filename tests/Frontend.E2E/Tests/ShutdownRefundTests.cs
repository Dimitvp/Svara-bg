using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// S1: seated players never lose their table chips when the Game service stops or crashes.
/// Two guests sit down and a hand is dealt (antes and one action in the pot); then Game goes down
/// mid-hand. No hand is ever completed, so each balance in Identity must end up exactly where it
/// was before the buy-in. These tests stop and start the local Docker stack's game container.
/// </summary>
[TestFixture]
[NonParallelizable] // takes the Game service down
public sealed class ShutdownRefundTests : BrowserTest
{
    private const string ServerRestarting = "Сървърът се рестартира. Стотинките ти са върнати.";
    private const string OtherTable       = "Вече си на друга маса.";

    [Test]
    public async Task Graceful_Stop_Mid_Hand_Returns_Every_Buy_In()
    {
        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await using var b = await SvaraClient.CreateAsync(Browser, "B");
        var (balanceA, balanceB) = await SeatBothMidHandAsync(a, b);

        var since = a.Mark();
        await GameContainer.StopAsync();
        try
        {
            // The server said so before it went away, and sent the player back to the lobby.
            await a.WaitForHubAsync("ServerRestarting", since: since);
            await a.Page.WaitForURLAsync("**/lobby");
        }
        finally
        {
            await GameContainer.StartAsync();
        }

        Assert.That(await a.ReloadAndReadBalanceAsync(), Is.EqualTo(balanceA), "A's buy-in must be back");
        Assert.That(await b.ReloadAndReadBalanceAsync(), Is.EqualTo(balanceB), "B's buy-in must be back");
    }

    [Test]
    public async Task Crash_Mid_Hand_Returns_Every_Buy_In_After_Restart_And_Nobody_Is_Locked_Out()
    {
        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await using var b = await SvaraClient.CreateAsync(Browser, "B");
        var (balanceA, balanceB) = await SeatBothMidHandAsync(a, b);

        await GameContainer.KillAsync();
        await GameContainer.StartAsync();

        // The seat escrow is paid out while Game starts, before it accepts connections.
        Assert.That(await a.ReloadAndReadBalanceAsync(), Is.EqualTo(balanceA), "A's buy-in must be back");
        Assert.That(await b.ReloadAndReadBalanceAsync(), Is.EqualTo(balanceB), "B's buy-in must be back");

        // The killed process never released A's table lock; the restart must have.
        await a.Page.GotoAsync("/lobby");
        var table = await a.FindEmptyHouseTableAsync();
        await a.JoinTableFromLobbyAsync(table);
        await Expect(a.Page.GetByText(OtherTable, new() { Exact = true })).ToHaveCountAsync(0);
        await a.WaitForHubAsync("TableUpdated", s => s.TableId() == table && s.IsSeated(a.PlayerId!));
        await a.LeaveTableAsync();
    }

    /// <summary>Both sit at an empty house table and a hand is dealt; returns their balances before the buy-in.</summary>
    private static async Task<(decimal? A, decimal? B)> SeatBothMidHandAsync(SvaraClient a, SvaraClient b)
    {
        await a.LoginAsGuestAsync();
        await b.LoginAsGuestAsync();
        var balances = (a.Chips, b.Chips);

        var table = await a.FindEmptyHouseTableAsync();
        await a.JoinTableFromLobbyAsync(table);
        await b.JoinTableFromLobbyAsync(table);
        await a.StartRoundAsync(voter: b);

        // One more action so the pot holds more than the antes.
        await (await WhoseTurnAsync(a, b)).TakeNonFoldingActionAsync();
        return balances;
    }

    private static async Task<SvaraClient> WhoseTurnAsync(SvaraClient a, SvaraClient b)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(PlaywrightSettings.DefaultTimeoutMs * 2);
        while (DateTime.UtcNow < deadline)
        {
            if (await a.YourTurnBanner.IsVisibleAsync()) return a;
            if (await b.YourTurnBanner.IsVisibleAsync()) return b;
            await Task.Delay(200);
        }
        Assert.Fail("Neither player got the turn after the hand was dealt");
        return null!;
    }
}

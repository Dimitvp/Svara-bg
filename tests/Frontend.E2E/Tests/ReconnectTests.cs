using System.Text.Json;
using System.Text.RegularExpressions;
using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// F2: table membership survives a SignalR automatic reconnect (docs/analysis/bots-b0-analysis.md
/// §7 risk 1). Real Chromium against the running Docker stack, one browser context per player.
///
/// Timing the tests rely on — change them together:
///   * server: a dropped seat is removed after GameLimits.DisconnectGracePeriodSeconds = 30 s;
///   * browser: gameHubReconnectPolicy (game-hub.service.ts) retries every 2 s (±0.5 s) for the
///     first 30 s, then every 10 s.
/// A 5 s outage is therefore back well inside the grace period, while a 35 s outage is only
/// back (~40 s after the drop) once the seat has been released.
/// </summary>
[TestFixture]
[NonParallelizable] // the scenarios compete for the same handful of house tables
public sealed class ReconnectTests : BrowserTest
{
    private static readonly TimeSpan BriefOutage = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongOutage  = TimeSpan.FromSeconds(35);

    private const string Restored      = "Връзката е възстановена.";
    private const string ReturnedHome  = "Връзката беше прекъсната твърде дълго. Върнат си в лобито.";
    private const string OtherTable    = "Вече си на друга маса.";

    [Test]
    public async Task Brief_Outage_On_Own_Turn_Player_Stays_Seated_Gets_Cards_Back_And_Still_Acts()
    {
        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await using var b = await SvaraClient.CreateAsync(Browser, "B");
        await a.LoginAsGuestAsync();
        await b.LoginAsGuestAsync();

        var tableId = await a.FindEmptyHouseTableAsync();
        await a.JoinTableFromLobbyAsync(tableId);
        await b.JoinTableFromLobbyAsync(tableId);
        await a.StartRoundAsync(voter: b);

        try
        {
            // Drop A while it is A's turn — the case that hurts most, and one where the round
            // cannot finish without A, so the outcome doesn't depend on who happened to deal.
            await PlayUntilTurnOfAsync(actor: a, other: b);

            var sinceA = a.Mark();
            var sinceB = b.Mark();
            await a.GoOfflineForAsync(BriefOutage);

            // The server really lost A — the other player watched A's seat go Disconnected.
            var dropped = await b.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tableId && s.SeatStatus(a.PlayerId!) == "Disconnected", since: sinceB);

            // ...and was told how long the seat is held, as the server counts it.
            var graceLeft = dropped.DisconnectGraceSecondsRemaining(a.PlayerId!);
            Assert.That(graceLeft, Is.InRange(1, 30), "the seat's remaining grace period");
            await Expect(b.Page.GetByText(new Regex(@"изгуби връзка\. Мястото се пази още \d+ сек\."))).ToBeVisibleAsync();

            await Expect(a.Page.GetByText(Restored, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });
            Assert.That(a.Page.Url, Does.EndWith($"/table/{tableId}"), "A must not be bounced out of the table");

            var hand = await a.WaitForHubAsync("HandDealt", since: sinceA);
            Assert.That(hand.GetArrayLength(), Is.EqualTo(3), "RejoinTable must re-deliver A's own hand");
            var back = await a.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tableId && s.SeatStatus(a.PlayerId!) is not (null or "Disconnected"), since: sinceA);
            await b.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tableId && s.SeatStatus(a.PlayerId!) is not (null or "Disconnected"), since: sinceB);

            // ...and the turn waited for A, who can now take it.
            await Expect(a.YourTurnBanner).ToBeVisibleAsync();
            Assert.That(back.CurrentActorId(), Is.EqualTo(a.PlayerId), "the outage must not have cost A its turn");
            var before   = Fingerprint(back);
            var sinceAct = a.Mark();
            await a.TakeNonFoldingActionAsync();
            await a.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tableId && Fingerprint(s) != before, since: sinceAct);
        }
        finally
        {
            await a.LeaveTableAsync();
            await b.LeaveTableAsync();
        }
    }

    [Test]
    public async Task Long_Outage_Returns_Player_To_Lobby_And_Credits_Buy_In_Back()
    {
        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await a.LoginAsGuestAsync();
        var balanceBefore = a.Chips;

        var tableId = await a.FindEmptyHouseTableAsync();
        await a.JoinTableFromLobbyAsync(tableId);

        await a.GoOfflineForAsync(LongOutage);

        await Expect(a.Page.GetByText(ReturnedHome, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 40_000 });
        await a.Page.WaitForURLAsync("**/lobby");
        await Expect(a.Page.GetByText(Restored, new() { Exact = true })).ToHaveCountAsync(0);

        // The seat is gone and the buy-in is back — a reload re-reads the balance from Identity.
        var balanceAfter = await a.ReloadAndReadBalanceAsync();
        Assert.That(balanceAfter, Is.EqualTo(balanceBefore), "the 100-chip buy-in must be credited back");
        await Expect(a.Page.Locator($".table-card[data-table-id='{tableId}'] .table-card__seats"))
            .ToContainTextAsync("0/");
    }

    [Test]
    public async Task After_Brief_Outage_The_One_Table_Rule_Still_Holds()
    {
        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await a.LoginAsGuestAsync();

        var tables = await a.FindEmptyHouseTablesAsync(2);
        await a.JoinTableFromLobbyAsync(tables[0].Id);

        try
        {
            await a.GoOfflineForAsync(BriefOutage);
            await Expect(a.Page.GetByText(Restored, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });

            // Same user, second tab — a separate SignalR connection that knows nothing about the
            // first one. The disconnect released the one-table lock; the rejoin must have taken
            // it back, or this join would succeed and seat the player at two tables at once.
            var secondTab = await a.Context.NewPageAsync();
            await secondTab.GotoAsync("/lobby");
            await a.ClickJoinInLobbyAsync(tables[1].Id, tab: secondTab);

            await Expect(secondTab.GetByText(OtherTable, new() { Exact = true })).ToBeVisibleAsync();
            Assert.That(secondTab.Url, Does.EndWith("/lobby"));
            await secondTab.CloseAsync();
        }
        finally
        {
            await a.LeaveTableAsync();
        }
    }

    [Test]
    public async Task Kibik_Watching_Two_Tables_Keeps_Receiving_Both_After_Brief_Outage()
    {
        await using var kibik = await SvaraClient.CreateAsync(Browser, "Kibik");
        await kibik.LoginAsAdminAsync(); // the /kibik grid view needs a full account
        await using var p1 = await SvaraClient.CreateAsync(Browser, "P1");
        await using var p2 = await SvaraClient.CreateAsync(Browser, "P2");
        await p1.LoginAsGuestAsync();
        await p2.LoginAsGuestAsync();

        var tables = await kibik.FindEmptyHouseTablesAsync(2);
        await kibik.WatchTableFromLobbyAsync(tables[0].Id);
        await kibik.WatchTableFromKibikSidebarAsync(tables[1].Name);
        await Expect(kibik.Page.Locator("app-game-table")).ToHaveCountAsync(2);
        await kibik.WaitForTablesRenderedAsync();

        try
        {
            var since = kibik.Mark();
            await kibik.GoOfflineForAsync(BriefOutage);
            await Expect(kibik.Page.GetByText(Restored, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });

            // Something happens at each table after the reconnect; the kibik must see both.
            await p1.JoinTableFromLobbyAsync(tables[0].Id);
            await p2.JoinTableFromLobbyAsync(tables[1].Id);
            await kibik.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tables[0].Id && s.IsSeated(p1.PlayerId!), since: since);
            await kibik.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tables[1].Id && s.IsSeated(p2.PlayerId!), since: since);

            await Expect(kibik.Page.Locator("app-game-table")).ToHaveCountAsync(2);
            Assert.That(kibik.Page.Url, Does.EndWith("/kibik"));
        }
        finally
        {
            await p1.LeaveTableAsync();
            await p2.LeaveTableAsync();
        }
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Lets <paramref name="other"/> take harmless turns until <paramref name="actor"/>'s HUD says
    /// it is its turn. Safe at the start of a round: with two players the round can't finish
    /// before both have acted.
    /// </summary>
    private static async Task PlayUntilTurnOfAsync(SvaraClient actor, SvaraClient other)
    {
        for (var step = 0; step < 4; step++)
        {
            // The two players are separate pages, so poll both rather than combine locators.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline
                   && !await actor.YourTurnBanner.IsVisibleAsync()
                   && !await other.YourTurnBanner.IsVisibleAsync())
                await Task.Delay(100);

            if (await actor.YourTurnBanner.IsVisibleAsync()) return;
            if (!await other.YourTurnBanner.IsVisibleAsync()) break;

            // Wait for the action to land before looking again. The banner alone can't tell:
            // skipping the blind can hand the first normal-betting turn right back to the same
            // player, so it never disappears.
            var offered = await other.OfferedActionsAsync();
            await other.TakeNonFoldingActionAsync();
            var landed = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < landed && await other.OfferedActionsAsync() == offered)
                await Task.Delay(100);
        }
        Assert.Fail($"It never became {actor.Name}'s turn.");
    }

    /// <summary>Changes whenever an action is accepted: the phase, whose turn, or the pot moved.</summary>
    private static string Fingerprint(JsonElement state) =>
        $"{state.Phase()}|{state.CurrentActorId()}|{state.GetProperty("pot").GetRawText()}";
}

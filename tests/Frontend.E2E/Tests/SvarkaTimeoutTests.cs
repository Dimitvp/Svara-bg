using System.Text.Json;
using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// F3: a Svarka never stalls the table. Two guests play a hand to showdown; Game's local test hook
/// makes it a tie. Neither tied player presses "Продължи сварката" — the server must continue the
/// Svarka on its own (GameLimits.SvarkaAutoContinueSeconds = 30 s after it starts).
/// </summary>
[TestFixture]
[NonParallelizable] // competes for the house tables
public sealed class SvarkaTimeoutTests : BrowserTest
{
    private static readonly TimeSpan AutoContinueWithin = TimeSpan.FromSeconds(45);

    [Test]
    public async Task A_Svarka_Nobody_Continues_Proceeds_On_Its_Own()
    {
        if (PlaywrightSettings.GameInternalKey is null)
            Assert.Ignore("E2E_GAME_INTERNAL_KEY not set — this test needs Game's Svarka test hook.");

        await using var a = await SvaraClient.CreateAsync(Browser, "A");
        await using var b = await SvaraClient.CreateAsync(Browser, "B");
        await a.LoginAsGuestAsync();
        await b.LoginAsGuestAsync();

        var tableId = await a.FindEmptyHouseTableAsync();
        await a.JoinTableFromLobbyAsync(tableId);
        await b.JoinTableFromLobbyAsync(tableId);
        try
        {
            await TieNextShowdownAsync(tableId);
            await a.StartRoundAsync(voter: b);

            var since = a.Mark();
            await PlayToShowdownAsync(a, b, tableId, since);
            var svarka = await a.WaitForHubAsync("TableUpdated", s => s.TableId() == tableId && s.Phase() == "Svarka", since: since);
            var potAtSvarka = Pot(svarka);

            // Nobody clicks. The next hand of the Svarka must still be dealt.
            var sinceSvarka = a.Mark();
            var continued = await a.WaitForHubAsync("TableUpdated",
                s => s.TableId() == tableId && s.Phase() is "BlindBet" or "NormalBet",
                since: sinceSvarka, timeoutMs: (int)AutoContinueWithin.TotalMilliseconds);

            await a.WaitForHubAsync("HandDealt", since: sinceSvarka);
            await b.WaitForHubAsync("HandDealt", since: sinceSvarka);
            Assert.That(Pot(continued), Is.EqualTo(potAtSvarka), "the pot carries over; nobody joined, so nobody paid a fee");
        }
        finally
        {
            await a.LeaveTableAsync();
            await b.LeaveTableAsync();
        }
    }

    private static decimal Pot(JsonElement state) => state.GetProperty("pot").GetDecimal();

    /// <summary>Whoever's turn it is skips the blind or checks, until the hand reaches showdown.</summary>
    private static async Task PlayToShowdownAsync(SvaraClient a, SvaraClient b, string tableId, int since)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if (a.HasReceived("TableUpdated", s => s.TableId() == tableId && s.Phase() == "Svarka", since)) return;
            foreach (var player in new[] { a, b })
            {
                if (!await player.YourTurnBanner.IsVisibleAsync()) continue;
                var before = await player.OfferedActionsAsync();
                await player.TakeNonFoldingActionAsync();
                // Wait for the action to land before looking for the next turn.
                var settle = DateTime.UtcNow.AddSeconds(20);
                while (await player.OfferedActionsAsync() == before && await player.YourTurnBanner.IsVisibleAsync()
                       && DateTime.UtcNow < settle)
                    await Task.Delay(200);
            }
            await Task.Delay(200);
        }
        Assert.Fail("The hand never reached the Svarka");
    }

    private static async Task TieNextShowdownAsync(string tableId)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{PlaywrightSettings.GameUrl}/api/internal/test-hooks/tables/{tableId}/tie-next-showdown");
        request.Headers.Add("X-Internal-Key", PlaywrightSettings.GameInternalKey);
        using var response = await http.SendAsync(request);
        Assert.That((int)response.StatusCode, Is.EqualTo(204),
            "Game's Svarka test hook is off — recreate game with docker-compose.e2e.yml (see the README)");
    }
}

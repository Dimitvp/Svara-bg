using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// The table page when its graphics fail to load — the PixiJS renderer is a lazy chunk, so a
/// network drop while a table is opening leaves the canvas without a renderer. The page must
/// show a Bulgarian error with working "Опитай отново" and "Напусни", never a dead end.
/// Chromium caches a failed chunk import for the page's lifetime, so the retry that works here
/// is the page reload the app falls back to — the test only asserts the player's outcome.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class TableInitFailureTests : BrowserTest
{
    private const string GraphicsError = "Неуспешно зареждане на графичния модул";

    [Test]
    public async Task Retry_Loads_The_Table_After_The_Network_Is_Back()
    {
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        await player.LoginAsGuestAsync();
        var tableId = await player.FindEmptyHouseTableAsync();

        var outage = await FailTableGraphicsAsync(player);
        await player.ClickJoinInLobbyAsync(tableId);
        await player.Page.WaitForURLAsync($"**/table/{tableId}");
        await ExpectGraphicsErrorAsync(player);

        await outage.EndAsync();
        var since = player.Mark();
        await GraphicsErrorOverlay(player).GetByRole(AriaRole.Button, new() { Name = "Опитай отново" }).ClickAsync();

        // The overlay first, or the render check below could still see the pre-click page.
        await Expect(GraphicsErrorOverlay(player)).ToBeHiddenAsync();
        await player.WaitForTablesRenderedAsync();
        var state = await player.WaitForHubAsync("TableUpdated", since: since);
        Assert.That(state.IsSeated(player.PlayerId!), Is.True, "the retry must bring back the player's seat, not just a picture");
    }

    [Test]
    public async Task Leave_Vacates_The_Seat_And_Returns_To_The_Lobby()
    {
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        await player.LoginAsGuestAsync();
        var tableId = await player.FindEmptyHouseTableAsync();

        await FailTableGraphicsAsync(player);
        await player.ClickJoinInLobbyAsync(tableId);
        await player.Page.WaitForURLAsync($"**/table/{tableId}");
        await ExpectGraphicsErrorAsync(player);

        // The error overlay covers the HUD's own "← Напусни", so it carries its own.
        await GraphicsErrorOverlay(player).GetByRole(AriaRole.Button, new() { Name = "Напусни" }).ClickAsync();

        await player.Page.WaitForURLAsync("**/lobby");
        var seats = player.Page.Locator($".table-card[data-table-id='{tableId}'] .table-card__seats");
        await Expect(seats).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^\s*0/"));
    }

    /// <summary>The error state, not an endless "Зареждане…".</summary>
    private async Task ExpectGraphicsErrorAsync(SvaraClient player)
    {
        await Expect(GraphicsErrorOverlay(player)).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(player.Page.Locator(".table-overlay--center[aria-busy='true']")).ToHaveCountAsync(0);
    }

    private static ILocator GraphicsErrorOverlay(SvaraClient player) =>
        player.Page.GetByRole(AriaRole.Alert).Filter(new() { HasTextString = GraphicsError });

    /// <summary>
    /// Fails every lazy JS chunk requested once the browser is on the table page — the table
    /// component itself loads (Angular fetches it before the URL changes), but the PixiJS renderer
    /// chunk it pulls in on first render does not, exactly as with a brief network drop.
    /// </summary>
    private static async Task<GraphicsOutage> FailTableGraphicsAsync(SvaraClient player)
    {
        var outage = new GraphicsOutage(player.Page);
        await player.Page.RouteAsync("**/chunk-*.js", outage.HandleAsync);
        return outage;
    }

    private sealed class GraphicsOutage(IPage page)
    {
        private volatile bool _over;

        public async Task HandleAsync(IRoute route)
        {
            try
            {
                if (!_over && page.Url.Contains("/table/")) await route.AbortAsync("internetdisconnected");
                else await route.ContinueAsync();
            }
            catch (Exception) { /* page closed mid-request */ }
        }

        public Task EndAsync()
        {
            _over = true;
            return Task.CompletedTask;
        }
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Svara.Frontend.E2E.Support;

/// <summary>
/// One real player: its own browser context (cookies, localStorage, network conditions), one
/// page, and a recorder of every SignalR message the browser actually receives on /gamehub —
/// cards are drawn on a canvas, so "did the player get their hand back" is asserted on the wire,
/// while toasts, navigation and buttons are asserted on the DOM.
/// </summary>
public sealed class SvaraClient : IAsyncDisposable
{
    private const char RecordSeparator = '\u001e';

    /// <summary>For clicks on a page running the table's WebGL animation loop (see TakeNonFoldingActionAsync).</summary>
    private const int SlowClickTimeoutMs = 20_000;

    private readonly List<HubMessage> _messages = [];
    private readonly List<(IWebSocketRoute Page, IWebSocketRoute Server)> _liveSockets = [];
    private readonly List<(IWebSocketRoute Page, IWebSocketRoute Server)> _liveChatSockets = [];
    private readonly object _lock = new();
    private int _socketsOpened;

    public string Name { get; }
    public IBrowserContext Context { get; }
    public IPage Page { get; }
    public string? PlayerId { get; private set; }

    /// <summary>Balance from the latest /connect/userinfo the app fetched (login or page load).</summary>
    public decimal? Chips { get; private set; }

    public int GameHubSocketsOpened => Volatile.Read(ref _socketsOpened);

    private SvaraClient(string name, IBrowserContext context, IPage page)
    {
        Name    = name;
        Context = context;
        Page    = page;

        // Every Playwright event callback in this class swallows its own failures: an exception
        // escaping one kills the whole driver connection ("Connection disposed") and hides the
        // real error behind it.
        //
        // The access token only ever lives in memory, so identity and balance are read off the
        // userinfo response the app itself requests after every login and page load.
        context.Response += async (_, response) =>
        {
            try
            {
                if (!response.Url.Contains("/connect/userinfo") || !response.Ok) return;
                using var doc = JsonDocument.Parse(await response.TextAsync());
                var root = doc.RootElement;
                PlayerId = root.GetProperty("sub").GetString();
                if (root.TryGetProperty("chips", out var chips)) Chips = chips.GetDecimal();
            }
            catch (Exception) { /* page closed mid-read */ }
        };
    }

    /// <param name="phone">
    /// Emulates a phone browser (touch, mobile viewport rules) at <paramref name="phone"/>'s size.
    /// Only a mobile context widens its layout viewport when content overflows, as Chrome on
    /// Android does, so layout bugs of that kind only reproduce with it.
    /// </param>
    public static async Task<SvaraClient> CreateAsync(IBrowser browser, string name, ViewportSize? phone = null)
    {
        var options = new BrowserNewContextOptions { BaseURL = PlaywrightSettings.BaseUrl };
        if (phone is not null)
        {
            options.ViewportSize = phone;
            options.IsMobile     = true;
            options.HasTouch     = true;
        }
        var context = await browser.NewContextAsync(options);
        context.SetDefaultTimeout(PlaywrightSettings.DefaultTimeoutMs);
        // The committed analytics-config.js carries the production Umami website id, so without
        // this every E2E run would report dozens of fake guest visits to the live dashboard.
        await context.RouteAsync("https://analytics.svara.bg/**", route => route.AbortAsync());
        var page   = await context.NewPageAsync();
        var client = new SvaraClient(name, context, page);
        await client.RouteGameHubAsync();
        await client.RouteChatHubAsync();
        return client;
    }

    /// <summary>
    /// Every /gamehub WebSocket of the main tab is relayed through Playwright. That is what makes
    /// a real outage reproducible: Chromium's offline emulation (Context.SetOfflineAsync — the
    /// same switch as DevTools → Network → Offline) blocks new requests but leaves an
    /// already-open WebSocket untouched, so on its own it never drops the SignalR connection.
    /// Relaying also feeds the wire recorder. Frames are forwarded unmodified.
    /// </summary>
    private Task RouteGameHubAsync() =>
        Page.RouteWebSocketAsync(new Regex("/gamehub"), pageSide =>
        {
            var serverSide = pageSide.ConnectToServer();
            Interlocked.Increment(ref _socketsOpened);
            lock (_lock) _liveSockets.Add((pageSide, serverSide));

            // No OnClose handlers on purpose: without them Playwright forwards a close from
            // either side to the other by itself.
            pageSide.OnMessage(frame => Relay(frame, serverSide));
            serverSide.OnMessage(frame =>
            {
                Record(frame.Text);
                Relay(frame, pageSide);
            });
        });

    /// <summary>
    /// /chathub is relayed the same way, so a chat-only outage can be staged, and recorded into the
    /// same log (its targets — TableMessage, GlobalMessage, … — don't clash with the game hub's).
    /// </summary>
    private Task RouteChatHubAsync() =>
        Page.RouteWebSocketAsync(new Regex("/chathub"), pageSide =>
        {
            var serverSide = pageSide.ConnectToServer();
            lock (_lock) _liveChatSockets.Add((pageSide, serverSide));
            pageSide.OnMessage(frame =>
            {
                if (IgnoreChatTableLeaves && frame.Text?.Contains("\"target\":\"LeaveTable\"") == true) return;
                Relay(frame, serverSide);
            });
            serverSide.OnMessage(frame =>
            {
                Record(frame.Text);
                Relay(frame, pageSide);
            });
        });

    /// <summary>
    /// Behave like a modified client that never leaves a table's chat group by itself: its
    /// LeaveTable calls to /chathub are dropped on the way out. Whatever it still receives
    /// afterwards is up to the server alone.
    /// </summary>
    public bool IgnoreChatTableLeaves { get; set; }

    /// <summary>
    /// Sends a hub invocation on this page's live connection, as the page's own code would — e.g.
    /// what a button does whose target is only reachable on the canvas, or what a modified client
    /// could send. With <paramref name="invocationId"/> the server's answer is recorded as a
    /// "completion:{id}" message (see <see cref="WaitForHubAsync"/>).
    /// </summary>
    public async Task InvokeOnHubAsync(Hub hub, string target, object[] arguments, string? invocationId = null)
    {
        var sockets  = hub == Hub.Game ? _liveSockets : _liveChatSockets;
        var deadline = DateTime.UtcNow.AddMilliseconds(PlaywrightSettings.DefaultTimeoutMs);
        IWebSocketRoute? server = null;
        while (server is null)
        {
            lock (_lock) server = sockets.LastOrDefault().Server;
            if (server is not null) break;
            if (DateTime.UtcNow > deadline) Assert.Fail($"{Name}: no live {hub} hub connection to invoke {target} on");
            await Task.Delay(100);
        }
        var frame = new Dictionary<string, object> { ["type"] = 1, ["target"] = target, ["arguments"] = arguments };
        if (invocationId is not null) frame["invocationId"] = invocationId;
        server.Send(JsonSerializer.Serialize(frame) + RecordSeparator);
    }

    public enum Hub { Game, Chat }

    private static void Relay(IWebSocketFrame frame, IWebSocketRoute to)
    {
        // A frame can still arrive while its counterpart is being torn down by DropGameHubAsync.
        try
        {
            if (frame.Text is not null) to.Send(frame.Text);
            else if (frame.Binary is not null) to.Send(frame.Binary);
        }
        catch (Exception) { }
    }

    // ── Sign-in ──────────────────────────────────────────────────────────────

    public async Task LoginAsGuestAsync()
    {
        await Page.GotoAsync("/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "ИГРАЙ СЕГА" }).ClickAsync();
        await Page.WaitForURLAsync("**/lobby");
        await WaitForPlayerIdAsync();
    }

    /// <summary>Real PKCE flow through the Identity SignIn page, as a user would.</summary>
    public async Task LoginAsAdminAsync()
    {
        if (PlaywrightSettings.AdminEmail is null || PlaywrightSettings.AdminPassword is null)
            Assert.Ignore("E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD not set — this test needs a full account.");

        await Page.GotoAsync("/login");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Вход с акаунт" }).ClickAsync();
        await Page.Locator("#Input_Email").FillAsync(PlaywrightSettings.AdminEmail!);
        await Page.Locator("#pw-field").FillAsync(PlaywrightSettings.AdminPassword!);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Влез", Exact = true }).ClickAsync();
        await Page.WaitForURLAsync("**/lobby");
        await WaitForPlayerIdAsync();
    }

    /// <summary>Reloads the page, which makes the app read the balance from Identity again.</summary>
    public async Task<decimal?> ReloadAndReadBalanceAsync()
    {
        var responded = Page.WaitForResponseAsync(r => r.Url.Contains("/connect/userinfo") && r.Ok);
        await Page.ReloadAsync();
        await responded;
        await Task.Delay(200); // let the Response handler finish parsing
        return Chips;
    }

    private async Task WaitForPlayerIdAsync()
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(PlaywrightSettings.DefaultTimeoutMs);
        while ((PlayerId is null || Chips is null) && DateTime.UtcNow < deadline)
            await Task.Delay(100);
        Assert.That(PlayerId, Is.Not.Null, $"{Name}: never saw a /connect/userinfo response after login");
    }

    // ── Lobby ────────────────────────────────────────────────────────────────

    /// <summary>
    /// House tables with nobody seated, so tests don't collide with each other or with leftovers
    /// (a closed browser's seat lingers for the 30 s disconnect grace period).
    /// </summary>
    public async Task<IReadOnlyList<LobbyTable>> FindEmptyHouseTablesAsync(int count, IPage? tab = null)
    {
        var page  = tab ?? Page;
        var cards = page.Locator(".table-card--house");
        await cards.First.WaitForAsync();

        var empty = new List<LobbyTable>();
        foreach (var card in await cards.AllAsync())
        {
            var seats = (await card.Locator(".table-card__seats").InnerTextAsync()).Trim();
            if (!seats.StartsWith("0/")) continue;
            var id   = (await card.GetAttributeAsync("data-table-id"))!;
            var name = (await card.Locator(".tc__name").InnerTextAsync()).Trim();
            empty.Add(new LobbyTable(id, name));
            if (empty.Count == count) return empty;
        }
        Assert.Fail($"Needed {count} empty house table(s), found {empty.Count} — wait ~30 s for leftover seats from a previous run to expire.");
        return null!;
    }

    public async Task<string> FindEmptyHouseTableAsync() => (await FindEmptyHouseTablesAsync(1))[0].Id;

    /// <summary>Clicks through the lobby card and the "Играй" entry dialog.</summary>
    public async Task ClickJoinInLobbyAsync(string tableId, int chips = 100, IPage? tab = null)
    {
        var page = tab ?? Page;
        var card = page.Locator($".table-card[data-table-id='{tableId}']");
        await card.Locator(".table-card__chips").FillAsync(chips.ToString());
        await card.Locator(".btn--join").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Играй" }).ClickAsync();
    }

    public async Task JoinTableFromLobbyAsync(string tableId, int chips = 100)
    {
        await ClickJoinInLobbyAsync(tableId, chips);
        await Page.WaitForURLAsync($"**/table/{tableId}");
        await WaitForTablesRenderedAsync();
    }

    public async Task WatchTableFromLobbyAsync(string tableId)
    {
        var card = Page.Locator($".table-card[data-table-id='{tableId}']");
        await card.Locator(".btn--join").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Гледай (Кибик)" }).ClickAsync();
        await Page.WaitForURLAsync("**/kibik");
    }

    /// <summary>
    /// Waits until every table view on the page has finished loading its graphics. The PixiJS
    /// renderer is fetched as a lazy chunk; a user whose network drops is looking at a rendered
    /// table, so tests must not cut the network while that chunk is still in flight.
    /// </summary>
    public async Task WaitForTablesRenderedAsync()
    {
        await Page.WaitForFunctionAsync(
            "() => document.querySelector('app-game-table') !== null"
            + " && document.querySelector('app-game-table .table-overlay--center[aria-busy=\"true\"]') === null");
        Assert.That(await Page.GetByText("Неуспешно зареждане на графичния модул").CountAsync(), Is.Zero,
            $"{Name}: the table's graphics failed to load");
    }

    /// <summary>Adds another table to the kibik grid from the /kibik sidebar.</summary>
    public async Task WatchTableFromKibikSidebarAsync(string tableName)
    {
        var item = Page.Locator(".kls__item").Filter(new() { Has = Page.Locator(".kls__name", new() { HasTextString = tableName }) });
        await item.GetByRole(AriaRole.Button, new() { Name = "Гледай" }).ClickAsync();
    }

    // ── At the table ─────────────────────────────────────────────────────────

    /// <summary>
    /// This player asks to start a round, <paramref name="voter"/> accepts, and both are dealt.
    /// </summary>
    public async Task StartRoundAsync(SvaraClient voter)
    {
        var sinceMe    = Mark();
        var sinceVoter = voter.Mark();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Почни кръг" }).ClickAsync();
        await voter.Page.GetByRole(AriaRole.Button, new() { Name = "Да", Exact = true }).ClickAsync();
        await WaitForHubAsync("HandDealt", since: sinceMe);
        await voter.WaitForHubAsync("HandDealt", since: sinceVoter);
    }

    /// <summary>
    /// Takes a betting action that never ends the round early. Only valid on this player's turn.
    /// Blind betting: skip the blind. Normal betting: "Плащам" is only offered when there is
    /// something to call; with nothing to call, "Пас" is labelled "Оставаш" and is a check —
    /// the player stays in.
    /// Clicks exactly once: headless Chromium renders WebGL in software, the table's animation
    /// loop keeps the main thread busy, and a click can take seconds to be acknowledged after
    /// it has already been delivered — retrying on a timeout would take a second action.
    /// </summary>
    public async Task TakeNonFoldingActionAsync()
    {
        ILocator[] candidates =
        [
            Page.GetByRole(AriaRole.Button, new() { Name = "Без сляпо", Exact = true }),
            Page.Locator("button.act-btn--call", new() { HasTextString = "Плащам" }),
            Page.Locator("button.act-btn--fold", new() { HasTextString = "Оставаш" }),
        ];

        var deadline = DateTime.UtcNow.AddMilliseconds(PlaywrightSettings.DefaultTimeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var button in candidates)
            {
                if (!await button.IsVisibleAsync()) continue;
                await button.ClickAsync(new() { Timeout = SlowClickTimeoutMs });
                return;
            }
            await Task.Delay(100);
        }
        string hud;
        try { hud = (await Page.Locator("app-betting-hud").InnerTextAsync(new() { Timeout = 1000 })).Replace('\n', ' '); }
        catch (Exception) { hud = "(no betting HUD on the page)"; }
        Assert.Fail($"{Name}: no non-folding betting action was offered on its turn. HUD shows: \"{hud}\". "
                  + $"Last TableUpdated: {LatestAnyTableState()}");
    }

    private string LatestAnyTableState() =>
        TryFindLatest("TableUpdated", null, 0, out var s)
            ? $"phase={s.Phase()} actor={s.CurrentActorId()} seats=[{string.Join(", ", s.GetProperty("seats").EnumerateArray().Select(seat => $"{seat.GetProperty("status").GetString()}/{seat.GetProperty("chips").GetRawText()}"))}]"
            : "(none)";

    /// <summary>
    /// "Твой ред е!" — the HUD's own statement that this player may act now. Turn decisions go by
    /// this rather than by a TableUpdated on the wire: the server sends several updates in quick
    /// succession, and the one read last can be an intermediate state.
    /// </summary>
    public ILocator YourTurnBanner => Page.GetByText("Твой ред е! Вземи решение.");

    /// <summary>
    /// The betting buttons currently offered, as one string — changes when an action is taken
    /// (the phase moves on or the turn passes), unlike the HUD text, which ticks every second.
    /// </summary>
    public async Task<string> OfferedActionsAsync() =>
        string.Join(" | ", await Page.Locator("app-betting-hud button.act-btn").AllInnerTextsAsync());

    public async Task LeaveTableAsync()
    {
        try { await Page.GetByRole(AriaRole.Button, new() { Name = "← Напусни" }).ClickAsync(new() { Timeout = 3000 }); }
        catch (Exception) { /* already gone — the disconnect grace period cleans up anyway */ }
    }

    // ── Network ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A real network outage for this player only: the live game-hub socket is torn down on both
    /// sides (the server sees an abrupt disconnect and starts its grace period; the browser's
    /// SignalR client sees an unexpected close and starts auto-reconnecting), and offline
    /// emulation makes every reconnect attempt fail until <paramref name="duration"/> is over.
    /// </summary>
    public async Task GoOfflineForAsync(TimeSpan duration, bool includingChat = false)
    {
        await Context.SetOfflineAsync(true);
        await DropGameHubAsync();
        if (includingChat) await DropSocketsAsync(_liveChatSockets);
        await Task.Delay(duration);
        await Context.SetOfflineAsync(false);
    }

    /// <summary>
    /// Like <see cref="GoOfflineForAsync"/>, but only the chat hub's socket is torn down — the
    /// game hub's open socket is untouched by offline emulation and stays connected.
    /// </summary>
    public async Task DropChatHubForAsync(TimeSpan duration)
    {
        await Context.SetOfflineAsync(true);
        await DropSocketsAsync(_liveChatSockets);
        await Task.Delay(duration);
        await Context.SetOfflineAsync(false);
    }

    private Task DropGameHubAsync() => DropSocketsAsync(_liveSockets);

    private async Task DropSocketsAsync(List<(IWebSocketRoute Page, IWebSocketRoute Server)> sockets)
    {
        List<(IWebSocketRoute Page, IWebSocketRoute Server)> live;
        lock (_lock) { live = [.. sockets]; sockets.Clear(); }
        foreach (var (pageSide, serverSide) in live)
        {
            await CloseQuietlyAsync(serverSide);
            await CloseQuietlyAsync(pageSide);
        }
    }

    private static async Task CloseQuietlyAsync(IWebSocketRoute route)
    {
        // Closing one side can already have closed the other through Playwright's forwarding.
        // 4000: the page-side close runs WebSocket.close() in the browser, which only accepts
        // 1000 or 3000–4999 — and 1000 would read as a clean shutdown rather than an outage.
        try { await route.CloseAsync(new() { Code = 4000, Reason = "E2E: simulated network outage" }); }
        catch (Exception) { }
    }

    // ── SignalR wire recorder ────────────────────────────────────────────────

    /// <summary>A position in the message log; pass it as <c>since</c> to ignore anything older.</summary>
    public int Mark()
    {
        lock (_lock) return _messages.Count;
    }

    /// <summary>Newest message for <paramref name="target"/> (after <paramref name="since"/>) matching the condition.</summary>
    public async Task<JsonElement> WaitForHubAsync(
        string target, Func<JsonElement, bool>? predicate = null, int since = 0, int timeoutMs = PlaywrightSettings.DefaultTimeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (TryFindLatest(target, predicate, since, out var found)) return found;
            await Task.Delay(100);
        }
        throw new TimeoutException($"{Name}: no '{target}' matching the condition within {timeoutMs} ms");
    }

    /// <summary>Whether a message for <paramref name="target"/> matching the condition has arrived (no waiting).</summary>
    public bool HasReceived(string target, Func<JsonElement, bool>? predicate = null, int since = 0) =>
        TryFindLatest(target, predicate, since, out _);

    /// <summary>Latest TableUpdated for the table, or null if none arrived yet.</summary>
    public JsonElement? LatestTableState(string tableId) =>
        TryFindLatest("TableUpdated", s => s.TableId() == tableId, 0, out var found) ? found : null;

    private bool TryFindLatest(string target, Func<JsonElement, bool>? predicate, int since, out JsonElement found)
    {
        lock (_lock)
        {
            for (var i = _messages.Count - 1; i >= since; i--)
            {
                var m = _messages[i];
                if (m.Target == target && (predicate is null || predicate(m.Argument)))
                {
                    found = m.Argument;
                    return true;
                }
            }
        }
        found = default;
        return false;
    }

    private void Record(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var raw in text.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                // type 1 = invocation (server → client event); type 3 = the completion of a call,
                // kept as "completion:{id}" for calls sent by InvokeOnHubAsync. Pings (6) and the
                // handshake ({}) are skipped.
                if (!root.TryGetProperty("type", out var type)) continue;
                if (type.GetInt32() == 3 && root.TryGetProperty("invocationId", out var id))
                {
                    lock (_lock) _messages.Add(new HubMessage($"completion:{id.GetString()}", root.Clone()));
                    continue;
                }
                if (type.GetInt32() != 1) continue;
                var target = root.GetProperty("target").GetString()!;
                var args   = root.GetProperty("arguments");
                var arg    = args.GetArrayLength() > 0 ? args[0].Clone() : default;
                lock (_lock) _messages.Add(new HubMessage(target, arg));
            }
            catch (JsonException) { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Must not mask the test's own failure if the driver connection is already gone.
        try
        {
            // Last screen of every player, kept per test — the first thing to look at when one fails.
            var dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "e2e-artifacts", TestContext.CurrentContext.Test.Name);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{Name}.png");
            await Page.ScreenshotAsync(new() { Path = file, Timeout = 5000 });
            TestContext.AddTestAttachment(file, $"{Name}: last screen");
        }
        catch (Exception) { }

        try { await Context.CloseAsync(); }
        catch (Exception) { }
    }

    private sealed record HubMessage(string Target, JsonElement Argument);
}

public sealed record LobbyTable(string Id, string Name);

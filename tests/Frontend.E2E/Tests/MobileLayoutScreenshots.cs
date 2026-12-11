using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// Not a check: screenshots of the lobby and the table at desktop and phone sizes, for comparing
/// layout changes before and after (the phone work in .claude/reports/cc-prompt-mobile-portrait-layout.md).
/// Desktop sizes come from a desktop context, phone sizes from an emulated phone. Each player is
/// shot on its own turn (the betting buttons showing) and while the other one acts.
/// Run it on its own; E2E_SCREENSHOT_TAG names the set (default "baseline"):
///   E2E_SCREENSHOT_TAG=phase-1 dotnet test tests/Frontend.E2E --filter MobileLayoutScreenshots
/// Output: bin/Debug/net10.0/e2e-artifacts/mobile-layout/&lt;tag&gt;/&lt;size&gt;-&lt;scene&gt;.png
/// </summary>
[TestFixture]
[Explicit("Produces screenshots for review, asserts nothing about the layout")]
[NonParallelizable] // competes for the house tables
public sealed class MobileLayoutScreenshots : BrowserTest
{
    private static readonly ViewportSize[] DesktopSizes = [new() { Width = 1920, Height = 1080 }, new() { Width = 1366, Height = 768 }];

    // 780×250 is a landscape phone with the browser's tab strip and address bar showing.
    private static readonly ViewportSize[] PhoneSizes =
    [
        new() { Width = 844, Height = 390 }, new() { Width = 780, Height = 250 },
        new() { Width = 390, Height = 844 }, new() { Width = 360, Height = 740 }, new() { Width = 375, Height = 667 },
    ];

    /// <summary>The table redraws its canvas on resize; give it time to settle before the shot.</summary>
    private const int SettleMs = 900;

    private static string Tag => Environment.GetEnvironmentVariable("E2E_SCREENSHOT_TAG") ?? "baseline";

    [Test]
    public async Task Lobby_And_Table_At_Desktop_And_Phone_Sizes()
    {
        await using var desktop = await SvaraClient.CreateAsync(Browser, "desktop");
        await using var phone   = await SvaraClient.CreateAsync(Browser, "phone", PhoneSizes[2]);
        await desktop.LoginAsGuestAsync();
        await phone.LoginAsGuestAsync();

        await ShootLobbyAsync(desktop, DesktopSizes);
        await ShootLobbyAsync(phone, PhoneSizes);

        var tableId = await desktop.FindEmptyHouseTableAsync();
        await desktop.JoinTableFromLobbyAsync(tableId);
        await phone.JoinTableFromLobbyAsync(tableId);
        try
        {
            await desktop.StartRoundAsync(voter: phone);
            await ShootBothTurnsAsync(desktop, phone);
            // The hand is over: the other player's cards and their score are shown.
            foreach (var (player, sizes) in new[] { (desktop, DesktopSizes), (phone, PhoneSizes) })
            {
                foreach (var size in sizes)
                {
                    await player.Page.SetViewportSizeAsync(size.Width, size.Height);
                    await ShootAsync(player, size, "table-shown");
                }
                await PlayableSizeAsync(player);
            }
            await ShootOpenTableChatAsync(phone);
            await ShootTableMenuAsync(phone);
        }
        finally
        {
            await desktop.LeaveTableAsync();
            await phone.LeaveTableAsync();
        }
    }

    /// <summary>A fuller table on a portrait phone: five players, just dealt.</summary>
    [Test]
    public async Task Portrait_Table_With_Five_Players()
    {
        var phone   = await SvaraClient.CreateAsync(Browser, "phone", PhoneSizes[2]);
        var players = new List<SvaraClient> { phone };
        try
        {
            for (var i = 1; i < 5; i++) players.Add(await SvaraClient.CreateAsync(Browser, $"p{i}"));
            foreach (var player in players) await player.LoginAsGuestAsync();
            await PlayableSizeAsync(phone);

            var tableId = await phone.FindEmptyHouseTableAsync();
            foreach (var player in players) await player.JoinTableFromLobbyAsync(tableId);

            var since = phone.Mark();
            await players[1].Page.GetByRole(AriaRole.Button, new() { Name = "Почни кръг" }).ClickAsync();
            foreach (var voter in players.Where(p => p != players[1]))
                await voter.Page.GetByRole(AriaRole.Button, new() { Name = "Да", Exact = true }).ClickAsync();
            await phone.WaitForHubAsync("HandDealt", since: since);
            await Task.Delay(1500); // the deal animation

            foreach (var size in PhoneSizes.Where(s => s.Height > s.Width))
            {
                await phone.Page.SetViewportSizeAsync(size.Width, size.Height);
                await ShootAsync(phone, size, "table-5-players");
            }
            // Turned to landscape and back: the table must come back exactly as it was.
            var portrait = PhoneSizes[2];
            await phone.Page.SetViewportSizeAsync(PhoneSizes[0].Width, PhoneSizes[0].Height);
            await ShootAsync(phone, PhoneSizes[0], "table-5-players");
            await phone.Page.SetViewportSizeAsync(portrait.Width, portrait.Height);
            await ShootAsync(phone, portrait, "table-5-players-turned-back");
        }
        finally
        {
            foreach (var player in players)
            {
                await player.LeaveTableAsync();
                await player.DisposeAsync();
            }
        }
    }

    private static async Task ShootLobbyAsync(SvaraClient player, ViewportSize[] sizes)
    {
        await player.Page.Locator(".table-card").First.WaitForAsync();
        foreach (var size in sizes)
        {
            await player.Page.SetViewportSizeAsync(size.Width, size.Height);
            await ShootAsync(player, size, "lobby");
        }
        // The user menu, on the narrowest size, where it ran off the edge of the screen. Dispatched
        // rather than clicked: on a narrow phone other navbar buttons have covered this one.
        await player.Page.Locator(".navbar__user").DispatchEventAsync("click");
        await ShootAsync(player, sizes[^1], "lobby-menu");
        await player.Page.Locator(".navbar__backdrop").ClickAsync();
        await PlayableSizeAsync(player);
    }

    /// <summary>
    /// The size every player clicks at, whatever it was shot at: a portrait phone gets the
    /// full-screen "rotate your phone" prompt over the table, and a landscape phone can have the
    /// betting buttons cut off below the screen's edge.
    /// </summary>
    private static async Task PlayableSizeAsync(SvaraClient player)
    {
        await player.Page.SetViewportSizeAsync(1280, 720);
        await Task.Delay(SettleMs);
    }

    /// <summary>
    /// Plays skip-the-blind / check moves through the hand, shooting every turn: the player on
    /// turn at its sizes ("table-turn", then "table-turn-2", …), and at the first turn the other
    /// one too, as the waiting view. The blind round shows no cards and the next one does, so
    /// both kinds of turn are covered. Each turn lasts 30 s, enough for the shots, taken before
    /// the move. Done when the hand is over (no turn for a while) or after 5 turns.
    /// </summary>
    private static async Task ShootBothTurnsAsync(SvaraClient desktop, SvaraClient phone)
    {
        var sizesOf  = new Dictionary<SvaraClient, ViewportSize[]> { [desktop] = DesktopSizes, [phone] = PhoneSizes };
        var turns    = new Dictionary<SvaraClient, int> { [desktop] = 0, [phone] = 0 };
        var lastTurn = DateTime.UtcNow;
        while (turns.Values.Sum() < 5 && DateTime.UtcNow - lastTurn < TimeSpan.FromSeconds(10))
        {
            foreach (var (actor, other) in new[] { (desktop, phone), (phone, desktop) })
            {
                if (!await actor.YourTurnBanner.IsVisibleAsync()) continue;
                var turn = ++turns[actor];
                foreach (var size in sizesOf[actor])
                {
                    await actor.Page.SetViewportSizeAsync(size.Width, size.Height);
                    await ShootAsync(actor, size, turn == 1 ? "table-turn" : $"table-turn-{turn}");
                }
                if (turns.Values.Sum() == 1)
                {
                    foreach (var size in sizesOf[other])
                    {
                        await other.Page.SetViewportSizeAsync(size.Width, size.Height);
                        await ShootAsync(other, size, "table-wait");
                    }
                    await PlayableSizeAsync(other);
                }
                await PlayableSizeAsync(actor);
                var before = await actor.OfferedActionsAsync();
                await MoveOnAsync(actor);
                var settle = DateTime.UtcNow.AddSeconds(20);
                while (await actor.OfferedActionsAsync() == before && await actor.YourTurnBanner.IsVisibleAsync()
                       && DateTime.UtcNow < settle)
                    await Task.Delay(200);
                lastTurn = DateTime.UtcNow;
            }
            await Task.Delay(200);
        }
        Assert.That(turns.Values, Has.All.Positive, "both players should have had a turn to shoot");
    }

    /// <summary>The table's chat, opened, at every phone size.</summary>
    private static async Task ShootOpenTableChatAsync(SvaraClient player)
    {
        await player.Page.Locator(".tchat__toggle").DispatchEventAsync("click");
        foreach (var size in PhoneSizes)
        {
            await player.Page.SetViewportSizeAsync(size.Width, size.Height);
            await ShootAsync(player, size, "table-chat");
        }
        await PlayableSizeAsync(player);
    }

    /// <summary>The table menu (☰), which only a portrait phone has.</summary>
    private static async Task ShootTableMenuAsync(SvaraClient player)
    {
        foreach (var size in PhoneSizes.Where(s => s.Height > s.Width))
        {
            await player.Page.SetViewportSizeAsync(size.Width, size.Height);
            var menu = player.Page.GetByRole(AriaRole.Button, new() { Name = "Меню на масата" });
            if (!await menu.IsVisibleAsync()) continue;
            await menu.DispatchEventAsync("click");
            await ShootAsync(player, size, "table-menu");
            await player.Page.GetByRole(AriaRole.Button, new() { Name = "Затвори" }).DispatchEventAsync("click");
        }
        await PlayableSizeAsync(player);
    }

    /// <summary>
    /// Skips the blind or checks. Dispatched rather than clicked: an emulated phone keeps the
    /// scroll position of the sizes it was shot at, which can leave the button outside the
    /// table's clipped area — the very layout bug these screenshots are about.
    /// </summary>
    private static async Task MoveOnAsync(SvaraClient player)
    {
        ILocator[] candidates =
        [
            player.Page.GetByRole(AriaRole.Button, new() { Name = "Без сляпо", Exact = true }),
            player.Page.Locator("button.act-btn--call", new() { HasTextString = "Плащам" }),
            player.Page.Locator("button.act-btn--fold", new() { HasTextString = "Оставаш" }),
        ];
        foreach (var button in candidates)
        {
            if (!await button.IsVisibleAsync()) continue;
            await button.DispatchEventAsync("click");
            return;
        }
    }

    private static async Task ShootAsync(SvaraClient player, ViewportSize size, string scene)
    {
        await Task.Delay(SettleMs);
        var dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "e2e-artifacts", "mobile-layout", Tag);
        Directory.CreateDirectory(dir);
        await player.Page.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{size.Width}x{size.Height}-{scene}.png") });
    }
}

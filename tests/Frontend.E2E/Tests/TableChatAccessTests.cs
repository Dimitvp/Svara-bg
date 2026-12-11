using System.Text.Json;
using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// F2e: a table's chat is only for its participants — its seated players (also while in the
/// disconnect grace period) and approved kibitzers. Chat asks the Game service who they are.
/// Checks are made on the /chathub wire: a modified client, not the app's own UI, is what the
/// server has to stand up to.
/// </summary>
[TestFixture]
[NonParallelizable] // the admin account can own at most 3 open tables
public sealed class TableChatAccessTests : BrowserTest
{
    private const string TablePassword = "e2e-tajna";

    /// <summary>Chat caches Game's participant list for up to 2 s.</summary>
    private static readonly TimeSpan ParticipantsCache = TimeSpan.FromSeconds(3);

    [Test]
    public async Task Stranger_Cannot_Read_A_Private_Tables_Chat()
    {
        await using var admin = await SvaraClient.CreateAsync(Browser, "Admin");
        await admin.LoginAsAdminAsync();
        await using var stranger = await SvaraClient.CreateAsync(Browser, "Stranger");
        await stranger.LoginAsGuestAsync();

        var tableId = await CreatePrivateTableAsync(admin);
        try
        {
            await SitAsync(admin, tableId);
            await OpenTableChatAsync(admin);

            // A guest's chat connection opens with the first chat it uses.
            await stranger.Page.GetByRole(AriaRole.Button, new() { Name = "Отвори чат" }).ClickAsync();

            // Not seated, not a kibitzer: the server refuses the join outright...
            await stranger.InvokeOnHubAsync(SvaraClient.Hub.Chat, "JoinTable", [tableId], invocationId: "e2e-join");
            var join = await stranger.WaitForHubAsync("completion:e2e-join");
            Assert.That(join.TryGetProperty("error", out var error), Is.True, "JoinTable must be refused");
            Assert.That(error.GetString(), Does.Contain("само за играчите и кибиците"));

            // ...so what the table says never reaches the stranger.
            var secret = $"e2e secret {Guid.NewGuid():N}";
            await SendTableChatAsync(admin, secret);
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.That(ReceivedTableMessage(stranger, secret), Is.False, "a stranger must not receive the private table's chat");
        }
        finally
        {
            await admin.InvokeOnHubAsync(SvaraClient.Hub.Game, "DeleteTable", [tableId]);
        }
    }

    [Test]
    public async Task Kicked_Player_Stops_Receiving_The_Tables_Chat()
    {
        await using var admin = await SvaraClient.CreateAsync(Browser, "Admin");
        await admin.LoginAsAdminAsync();
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        await player.LoginAsGuestAsync();
        // A client that never leaves the chat group by itself: only the server can stop it.
        player.IgnoreChatTableLeaves = true;

        var tableId = await CreatePrivateTableAsync(admin);
        try
        {
            await SitAsync(admin, tableId);
            await SitAsync(player, tableId);
            await OpenTableChatAsync(admin);
            await OpenTableChatAsync(player);

            var before = $"e2e before {Guid.NewGuid():N}";
            await SendTableChatAsync(admin, before);
            await player.WaitForHubAsync("TableMessage", m => Content(m) == before);

            // The admin's "Изгони" (the seat menu opens from the canvas) — the same hub call.
            await admin.InvokeOnHubAsync(SvaraClient.Hub.Game, "KickPlayer", [tableId, player.PlayerId!]);
            await player.WaitForHubAsync("PlayerKicked");
            await Task.Delay(ParticipantsCache);

            var after = $"e2e after {Guid.NewGuid():N}";
            await SendTableChatAsync(admin, after);
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.That(ReceivedTableMessage(player, after), Is.False, "a kicked player must stop receiving the table's chat");
        }
        finally
        {
            await admin.InvokeOnHubAsync(SvaraClient.Hub.Game, "DeleteTable", [tableId]);
        }
    }

    [Test]
    public async Task Player_Back_From_A_Brief_Outage_Is_Still_In_The_Tables_Chat()
    {
        await using var admin = await SvaraClient.CreateAsync(Browser, "Admin");
        await admin.LoginAsAdminAsync();
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        await player.LoginAsGuestAsync();

        var tableId = await CreatePrivateTableAsync(admin);
        try
        {
            await SitAsync(admin, tableId);
            await SitAsync(player, tableId);
            await OpenTableChatAsync(admin);
            await OpenTableChatAsync(player);

            // Both hubs drop; the chat rejoins (F2b) while the seat is Disconnected or already
            // restored — a participant either way, so the rejoin must be accepted.
            await player.GoOfflineForAsync(TimeSpan.FromSeconds(5), includingChat: true);
            await Expect(player.Page.GetByText("Чат връзката е възстановена.", new() { Exact = true }))
                .ToBeVisibleAsync(new() { Timeout = 20_000 });

            var message = $"e2e back {Guid.NewGuid():N}";
            await SendTableChatAsync(admin, message);
            await player.WaitForHubAsync("TableMessage", m => Content(m) == message);
        }
        finally
        {
            await player.LeaveTableAsync();
            await admin.InvokeOnHubAsync(SvaraClient.Hub.Game, "DeleteTable", [tableId]);
        }
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>The admin creates a password-protected table from the lobby (not seated yet).</summary>
    private async Task<string> CreatePrivateTableAsync(SvaraClient admin)
    {
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Нова маса" }).ClickAsync();
        var dialog = admin.Page.Locator(".dialog");
        await dialog.Locator("#tableName").FillAsync($"e2e {Guid.NewGuid():N}"[..20]);
        await dialog.Locator("#tablePassword").FillAsync(TablePassword);
        await dialog.Locator("#tablePasswordConfirm").FillAsync(TablePassword);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Създай", Exact = true }).ClickAsync();

        await admin.Page.WaitForURLAsync("**/table/*");
        return admin.Page.Url.Split('/').Last();
    }

    /// <summary>Opens the table page, chooses "Играй" and buys in with the table's password.</summary>
    private async Task SitAsync(SvaraClient player, string tableId)
    {
        if (!player.Page.Url.EndsWith($"/table/{tableId}"))
            await player.Page.GotoAsync($"/table/{tableId}");
        var since = player.Mark();
        await player.Page.GetByRole(AriaRole.Button, new() { Name = "Играй" }).ClickAsync();
        await player.Page.GetByLabel("Парола за маса").FillAsync(TablePassword);
        await player.Page.GetByRole(AriaRole.Button, new() { Name = "Влез в играта" }).ClickAsync();
        await player.WaitForHubAsync("TableUpdated", s => s.TableId() == tableId && s.IsSeated(player.PlayerId!), since: since);
        await player.WaitForTablesRenderedAsync();
    }

    private async Task OpenTableChatAsync(SvaraClient player)
    {
        await player.Page.GetByRole(AriaRole.Button, new() { Name = "Чат на масата" }).ClickAsync();
        await Expect(player.Page.Locator(".tchat__body")).ToBeVisibleAsync();
        await Expect(player.Page.GetByText("Чатът на масата е само за играчите")).ToHaveCountAsync(0);
    }

    private async Task SendTableChatAsync(SvaraClient player, string text)
    {
        await player.Page.Locator(".tchat__input").FillAsync(text);
        await player.Page.Locator(".tchat__send").ClickAsync();
        await Expect(player.Page.Locator(".tchat-msg__text", new() { HasTextString = text })).ToBeVisibleAsync();
    }

    private static string? Content(JsonElement message) => message.GetProperty("content").GetString();

    private static bool ReceivedTableMessage(SvaraClient player, string text) =>
        player.HasReceived("TableMessage", m => Content(m) == text);
}

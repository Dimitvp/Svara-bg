using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// F2b: chat group membership survives a SignalR automatic reconnect of /chathub. The chat
/// client retries on the same schedule as the game hub (every ~2 s), so a 5 s outage is back
/// within a few seconds of the network returning.
/// </summary>
[TestFixture]
public sealed class ChatReconnectTests : BrowserTest
{
    private static readonly TimeSpan BriefOutage = TimeSpan.FromSeconds(5);

    private const string ChatRestored = "Чат връзката е възстановена.";

    [Test]
    public async Task Global_Chat_Shows_Messages_Sent_During_An_Outage_And_Keeps_Receiving()
    {
        await using var sender = await SvaraClient.CreateAsync(Browser, "Sender");
        await sender.LoginAsAdminAsync(); // guests can read the global chat but not write
        await using var reader = await SvaraClient.CreateAsync(Browser, "Reader");
        await reader.LoginAsGuestAsync();

        await OpenGlobalChatAsync(sender);
        await OpenGlobalChatAsync(reader);

        var run = Guid.NewGuid().ToString("N")[..8];
        // The reader has joined the global group once it sees a live message.
        await SendGlobalAsync(sender, $"e2e {run} before");
        await Expect(ChatMessage(reader, $"e2e {run} before")).ToBeVisibleAsync();

        var outage = reader.DropChatHubForAsync(BriefOutage);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await SendGlobalAsync(sender, $"e2e {run} during");
        await outage;

        await Expect(reader.Page.GetByText(ChatRestored, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });
        // Missed while offline: comes back with the history JoinGlobal re-sends on rejoin.
        await Expect(ChatMessage(reader, $"e2e {run} during")).ToBeVisibleAsync();

        // And the new connection is in the group again, so live messages still arrive.
        await SendGlobalAsync(sender, $"e2e {run} after");
        await Expect(ChatMessage(reader, $"e2e {run} after")).ToBeVisibleAsync();

        // The rejoin re-sends the recent history the reader mostly already has: none of it may
        // show up twice.
        foreach (var text in new[] { $"e2e {run} before", $"e2e {run} during", $"e2e {run} after" })
            await Expect(ChatMessage(reader, text)).ToHaveCountAsync(1);
    }

    private async Task OpenGlobalChatAsync(SvaraClient player)
    {
        await player.Page.GetByRole(AriaRole.Button, new() { Name = "Отвори чат" }).ClickAsync();
        await Expect(player.Page.Locator("app-global-chat-panel")).ToBeVisibleAsync();
    }

    private async Task SendGlobalAsync(SvaraClient player, string text)
    {
        await player.Page.Locator(".gchat__input").FillAsync(text);
        await player.Page.Locator(".gchat__send").ClickAsync();
        await Expect(ChatMessage(player, text)).ToBeVisibleAsync();
    }

    private static ILocator ChatMessage(SvaraClient player, string text) =>
        player.Page.Locator(".gchat-msg__text", new() { HasTextString = text });
}

using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>Lobby access rules and table listing.</summary>
[TestFixture]
public sealed class LobbyTests : BrowserTest
{
    [Test]
    public async Task Signed_Out_Visitor_Is_Sent_To_Login()
    {
        await using var visitor = await SvaraClient.CreateAsync(Browser, "Visitor");
        await visitor.Page.GotoAsync("/lobby");
        await visitor.Page.WaitForURLAsync("**/login");
    }

    [Test]
    public async Task Lobby_Lists_The_House_Tables()
    {
        await using var guest = await SvaraClient.CreateAsync(Browser, "Guest");
        await guest.LoginAsGuestAsync();

        await Expect(guest.Page.Locator(".table-card--house").First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Guest_Cannot_Open_The_Kibik_Grid()
    {
        await using var guest = await SvaraClient.CreateAsync(Browser, "Guest");
        await guest.LoginAsGuestAsync();

        await guest.Page.GotoAsync("/kibik");
        await guest.Page.WaitForURLAsync("**/lobby");
    }

    [Test]
    public async Task Full_Account_Can_Open_The_Create_Table_Dialog()
    {
        await using var user = await SvaraClient.CreateAsync(Browser, "User");
        await user.LoginAsAdminAsync();

        await user.Page.GetByRole(AriaRole.Button, new() { Name = "Нова маса" }).ClickAsync();
        await Expect(user.Page.Locator(".dialog").GetByRole(AriaRole.Heading, new() { Name = "Нова маса" })).ToBeVisibleAsync();
    }
}

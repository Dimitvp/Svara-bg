using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// Sign-in flows as a user meets them: the landing page's guest button, and the Angular
/// /login page handing off to the Identity SignIn page (authorization code + PKCE).
/// </summary>
[TestFixture]
public sealed class AuthTests : BrowserTest
{
    [Test]
    public async Task Guest_Play_Now_Lands_In_Lobby_With_A_Balance()
    {
        await using var guest = await SvaraClient.CreateAsync(Browser, "Guest");
        await guest.LoginAsGuestAsync();

        await Expect(guest.Page.Locator(".navbar__chips")).ToContainTextAsync("ст.");
    }

    [Test]
    public async Task Full_Account_Sign_In_Redirects_To_Lobby()
    {
        await using var user = await SvaraClient.CreateAsync(Browser, "User");
        await user.LoginAsAdminAsync();

        await Expect(user.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/lobby$"));
    }

    [Test]
    public async Task Unknown_Account_Shows_Error_And_Stays_On_Sign_In()
    {
        // A throwaway address, never the real account: failed attempts count toward the
        // five-strike lockout and would lock the E2E account out of every other test.
        await using var visitor = await SvaraClient.CreateAsync(Browser, "Visitor");
        var page = visitor.Page;

        await page.GotoAsync("/login");
        await page.GetByRole(AriaRole.Button, new() { Name = "Вход с акаунт" }).ClickAsync();
        await page.Locator("#Input_Email").FillAsync($"e2e-{Guid.NewGuid():N}@example.invalid");
        await page.Locator("#pw-field").FillAsync("Wrong-password-1!");
        await page.GetByRole(AriaRole.Button, new() { Name = "Влез", Exact = true }).ClickAsync();

        await Expect(page.Locator("p.error")).ToBeVisibleAsync();
        await Expect(page.Locator("#Input_Email")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Sign_Out_Returns_To_The_Landing_Page()
    {
        await using var user = await SvaraClient.CreateAsync(Browser, "User");
        await user.LoginAsAdminAsync();

        await user.Page.Locator(".navbar__user").ClickAsync();
        await user.Page.GetByRole(AriaRole.Button, new() { Name = "Изход" }).ClickAsync();

        await user.Page.WaitForURLAsync(PlaywrightSettings.BaseUrl.TrimEnd('/') + "/");
        await Expect(user.Page.GetByRole(AriaRole.Button, new() { Name = "ИГРАЙ СЕГА" })).ToBeVisibleAsync();
    }
}

using Svara.Frontend.E2E.Support;

namespace Svara.Frontend.E2E.Tests;

/// <summary>
/// After a deploy, a player still running the old bundle asks for lazy chunks that no longer
/// exist (404). The app reloads once, into the page the player was opening, and never loops.
/// The lazy route used is /terms, reached through the lobby footer's "Общи условия" link.
/// </summary>
[TestFixture]
public sealed class ChunkReloadTests : BrowserTest
{
    [Test]
    public async Task Missing_Lazy_Chunk_Recovers_After_One_Reload()
    {
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        var deploy = await StaleChunksAsync(player, staysMissing: false);
        await LoginAndSettleAsync(player);

        deploy.Arm();
        await player.Page.GetByRole(AriaRole.Link, new() { Name = "Общи условия" }).ClickAsync();

        await player.Page.WaitForURLAsync("**/terms");
        await Expect(player.Page.GetByRole(AriaRole.Heading, new() { Name = "Общи условия", Level = 1 })).ToBeVisibleAsync();
        Assert.That(deploy.MissingChunksServed, Is.EqualTo(1), "the test's stale chunk was never requested");
        Assert.That(deploy.PageLoads, Is.EqualTo(1), "exactly one reload");
    }

    [Test]
    public async Task Chunk_That_Stays_Missing_Reloads_Only_Once()
    {
        await using var player = await SvaraClient.CreateAsync(Browser, "Player");
        var deploy = await StaleChunksAsync(player, staysMissing: true);
        await LoginAndSettleAsync(player);

        deploy.Arm();
        await player.Page.GetByRole(AriaRole.Link, new() { Name = "Общи условия" }).ClickAsync();

        await player.Page.WaitForURLAsync("**/terms");
        await Task.Delay(5000); // room for a reload loop to show itself
        Assert.That(deploy.PageLoads, Is.EqualTo(1), "one reload, then the normal error — never a loop");
        Assert.That(deploy.MissingChunksServed, Is.EqualTo(2), "the original attempt and the one after the reload");
    }

    /// <summary>
    /// Into the lobby, and done loading: the lobby also fetches chunks of its own after it shows
    /// (the sound synthesiser starts once the player has clicked "Играй сега"), and one of those
    /// must not be the one the armed deploy turns into a 404 instead of the route's.
    /// </summary>
    private static async Task LoginAndSettleAsync(SvaraClient player)
    {
        await player.LoginAsGuestAsync();
        await player.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// Once armed, the first chunk the page asks for that it had not loaded before gets a 404,
    /// like a hashed file deleted by a deploy. <paramref name="staysMissing"/>: 404 for every
    /// later request of that file too (the reload did not help); otherwise only the first.
    /// </summary>
    private static async Task<StaleDeploy> StaleChunksAsync(SvaraClient player, bool staysMissing)
    {
        var deploy = new StaleDeploy(staysMissing);
        await player.Page.RouteAsync("**/chunk-*.js", deploy.HandleAsync);
        player.Page.Request += (_, request) => deploy.OnRequest(request, player.Page);
        return deploy;
    }

    private sealed class StaleDeploy(bool staysMissing)
    {
        private readonly HashSet<string> _loaded = [];
        private readonly object _lock = new();
        private bool _armed;
        private string? _missing;
        private int _missingServed;
        private int _pageLoads;

        public int MissingChunksServed { get { lock (_lock) return _missingServed; } }
        public int PageLoads           { get { lock (_lock) return _pageLoads; } }

        public void Arm() { lock (_lock) _armed = true; }

        public async Task HandleAsync(IRoute route)
        {
            var url = route.Request.Url;
            bool serveMissing;
            lock (_lock)
            {
                if (_armed && _missing is null && !_loaded.Contains(url)) _missing = url;
                serveMissing = url == _missing && (staysMissing || _missingServed == 0);
                if (serveMissing) _missingServed++;
                else _loaded.Add(url);
            }
            try
            {
                if (serveMissing) await route.FulfillAsync(new() { Status = 404, Body = "Not Found" });
                else await route.ContinueAsync();
            }
            catch (Exception) { /* page closed mid-request */ }
        }

        // Every event callback swallows its failures (see SvaraClient): one escaping kills the driver.
        public void OnRequest(IRequest request, IPage page)
        {
            try
            {
                if (!request.IsNavigationRequest || request.Frame != page.MainFrame) return;
                lock (_lock) if (_armed) _pageLoads++;
            }
            catch (Exception) { }
        }
    }
}

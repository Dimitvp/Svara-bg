using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Svara.Identity.Controllers;
using Svara.Identity.Data;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Identity.Tests;

/// <summary>
/// F1a: the /internal/chips/{userId}/debit endpoint must debit atomically (single conditional
/// UPDATE, no read-then-write) and AdjustChips must no longer silently clamp a negative delta.
/// Uses Sqlite (real relational provider) rather than the InMemory provider because
/// ExecuteUpdateAsync — the whole point of the atomic debit — is not supported by InMemory.
/// </summary>
public sealed class InternalControllerChipsTests : IDisposable
{
    private const string ApiKey = "test-internal-key";

    // A shared-cache Sqlite in-memory DB (identified by name) so multiple independent
    // connections/DbContexts — needed to issue genuinely concurrent requests, since a single
    // DbContext/SqliteConnection cannot safely serve two overlapping async operations — all see
    // the same data. `_connection` is kept open for the test's lifetime purely to anchor the
    // shared in-memory database alive (it's destroyed once every connection to it closes).
    private readonly string               _dataSource = $"file:{Guid.NewGuid()}?mode=memory&cache=shared";
    private readonly SqliteConnection     _connection;
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration       _config;
    private readonly List<SqliteConnection> _extraConnections = [];

    public InternalControllerChipsTests()
    {
        _connection = new SqliteConnection($"Data Source={_dataSource}");
        _connection.Open();

        _db = CreateContext(_connection);
        _db.Database.EnsureCreated();

        _config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Identity:InternalApiKey"] = ApiKey })
            .Build();
    }

    public void Dispose()
    {
        _db.Dispose();
        foreach (var c in _extraConnections) c.Dispose();
        _connection.Dispose();
    }

    private static ApplicationDbContext CreateContext(SqliteConnection connection)
    {
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
        return services.BuildServiceProvider().GetRequiredService<ApplicationDbContext>();
    }

    /// <summary>A fresh connection + DbContext against the same shared in-memory DB, for tests
    /// that need two operations to run genuinely concurrently rather than serialized through one
    /// DbContext.</summary>
    private InternalController CreateIndependentController(string? apiKeyHeader = ApiKey)
    {
        var connection = new SqliteConnection($"Data Source={_dataSource}");
        connection.Open();
        _extraConnections.Add(connection);

        return BuildController(CreateContext(connection), apiKeyHeader);
    }

    private InternalController CreateController(string? apiKeyHeader = ApiKey) => BuildController(_db, apiKeyHeader);

    private InternalController BuildController(ApplicationDbContext db, string? apiKeyHeader)
    {
        var httpContext = new DefaultHttpContext();
        if (apiKeyHeader is not null)
            httpContext.Request.Headers[InternalApiKey.HeaderName] = apiKeyHeader;

        return new InternalController(db, _config)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
    }

    private async Task<UserProfile> CreateUserAsync(decimal chips, bool isBot = false)
    {
        var userId = Guid.NewGuid().ToString();
        // UserProfile.UserId is a required FK to ApplicationUser (enforced by Sqlite, unlike the
        // InMemory provider) — the parent row has to exist first.
        _db.Users.Add(new ApplicationUser { Id = userId, UserName = $"player-{userId}", IsBot = isBot });
        var profile = new UserProfile { UserId = userId, Chips = chips };
        _db.UserProfiles.Add(profile);
        await _db.SaveChangesAsync();
        return profile;
    }

    // ── DebitChips ───────────────────────────────────────────────────────────

    [Fact]
    public async Task DebitChips_SufficientBalance_Returns200_AndDecreasesBalanceExactly()
    {
        var profile = await CreateUserAsync(1000m);

        var result = await CreateController().DebitChips(
            Guid.Parse(profile.UserId), new DebitChipsBody(300m, "buy-in"), default);

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.StatusCode.Should().Be(200);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(700m);
    }

    [Fact]
    public async Task DebitChips_InsufficientBalance_Returns409_AndLeavesBalanceUnchanged()
    {
        var profile = await CreateUserAsync(100m);

        var result = await CreateController().DebitChips(
            Guid.Parse(profile.UserId), new DebitChipsBody(1_000_000m, "buy-in"), default);

        var problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(409);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(100m);
    }

    [Fact]
    public async Task DebitChips_UnknownUser_Returns409()
    {
        var result = await CreateController().DebitChips(
            Guid.NewGuid(), new DebitChipsBody(10m, "buy-in"), default);

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(409);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task DebitChips_AmountNotPositive_Returns400(decimal amount)
    {
        var profile = await CreateUserAsync(100m);

        var result = await CreateController().DebitChips(
            Guid.Parse(profile.UserId), new DebitChipsBody(amount, "buy-in"), default);

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(400);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(100m);
    }

    [Fact]
    public async Task DebitChips_ConcurrentDebitsExceedingBalance_ExactlyOneSucceeds()
    {
        var profile = await CreateUserAsync(100m);
        var userId  = Guid.Parse(profile.UserId);

        // Two debits of 70 against a balance of 100, issued from independent connections so
        // they genuinely race at the SQLite engine level — only one can be honoured.
        var results = await Task.WhenAll(
            CreateIndependentController().DebitChips(userId, new DebitChipsBody(70m, "buy-in-a"), default),
            CreateIndependentController().DebitChips(userId, new DebitChipsBody(70m, "buy-in-b"), default));

        var statusCodes = results.Select(r => r switch
        {
            OkObjectResult ok  => ok.StatusCode,
            ObjectResult obj   => obj.StatusCode,
            _                  => null,
        }).ToList();

        statusCodes.Should().ContainSingle(c => c == 200);
        statusCodes.Should().ContainSingle(c => c == 409);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(30m); // exactly one 70-chip debit applied, never negative
    }

    [Fact]
    public async Task DebitChips_MissingApiKey_Returns401()
    {
        var profile = await CreateUserAsync(100m);

        var result = await CreateController(apiKeyHeader: null).DebitChips(
            Guid.Parse(profile.UserId), new DebitChipsBody(10m, "buy-in"), default);

        result.Should().BeOfType<UnauthorizedResult>();
    }

    [Fact]
    public async Task DebitChips_WrongApiKey_Returns401()
    {
        var profile = await CreateUserAsync(100m);

        var result = await CreateController(apiKeyHeader: "not-the-key").DebitChips(
            Guid.Parse(profile.UserId), new DebitChipsBody(10m, "buy-in"), default);

        result.Should().BeOfType<UnauthorizedResult>();
    }

    // ── AdjustChips hardening ───────────────────────────────────────────────

    [Fact]
    public async Task AdjustChips_NegativeDelta_Returns400_AndLeavesBalanceUnchanged()
    {
        var profile = await CreateUserAsync(50m);

        var result = await CreateController().AdjustChips(
            Guid.Parse(profile.UserId), new AdjustChipsBody(-1000m), default);

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(400);

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(50m);
    }

    [Fact]
    public async Task AdjustChips_PositiveDelta_StillIncreasesBalance()
    {
        var profile = await CreateUserAsync(50m);

        var result = await CreateController().AdjustChips(
            Guid.Parse(profile.UserId), new AdjustChipsBody(25m), default);

        result.Should().BeOfType<NoContentResult>();

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(75m);
    }

    [Fact]
    public async Task AdjustChips_UnknownUser_Returns404()
    {
        var result = await CreateController().AdjustChips(Guid.NewGuid(), new AdjustChipsBody(25m), default);

        result.Should().BeOfType<NotFoundResult>();
    }

    // ── Concurrency across the two endpoints ────────────────────────────────

    [Fact]
    public async Task ConcurrentDebitAndCredit_FinalBalanceIsExact()
    {
        var profile = await CreateUserAsync(500m);
        var userId  = Guid.Parse(profile.UserId);

        // A debit of 120 and a credit of 80, issued from independent connections so they
        // genuinely race — both are single atomic UPDATEs, so neither should observe or
        // overwrite a stale read from the other.
        var results = await Task.WhenAll(
            CreateIndependentController().DebitChips(userId, new DebitChipsBody(120m, "buy-in"), default),
            CreateIndependentController().AdjustChips(userId, new AdjustChipsBody(80m), default));

        results[0].Should().BeOfType<OkObjectResult>("the debit had enough balance to succeed");
        results[1].Should().BeOfType<NoContentResult>();

        await _db.Entry(profile).ReloadAsync();
        profile.Chips.Should().Be(500m - 120m + 80m);
    }

    // ── RefillBot ────────────────────────────────────────────────────────────

    [Fact]
    public async Task RefillBot_TopsABotUpToTheTarget()
    {
        var bot = await CreateUserAsync(1_500m, isBot: true);
        bot.AvatarUrl = "/avatars/defaults/avatar-m-4.jpg";
        await _db.SaveChangesAsync();

        var result = await CreateController().RefillBot(Guid.Parse(bot.UserId), new RefillBotBody(100_000m), default);

        result.Should().BeOfType<OkObjectResult>().Which.Value
            .Should().Be(new RefilledBot(100_000m, "/avatars/defaults/avatar-m-4.jpg"));
        await _db.Entry(bot).ReloadAsync();
        bot.Chips.Should().Be(100_000m);
    }

    [Fact]
    public async Task RefillBot_NeverLowersABotAboveTheTarget()
    {
        var bot = await CreateUserAsync(250_000m, isBot: true);

        await CreateController().RefillBot(Guid.Parse(bot.UserId), new RefillBotBody(100_000m), default);

        await _db.Entry(bot).ReloadAsync();
        bot.Chips.Should().Be(250_000m);
    }

    [Fact]
    public async Task RefillBot_RefusesARealPlayer_AndLeavesTheirBalance()
    {
        var player = await CreateUserAsync(10m);

        var result = await CreateController().RefillBot(Guid.Parse(player.UserId), new RefillBotBody(100_000m), default);

        result.Should().BeOfType<NotFoundResult>();
        await _db.Entry(player).ReloadAsync();
        player.Chips.Should().Be(10m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1_000_001)]
    public async Task RefillBot_RejectsATargetOutOfRange(decimal target)
    {
        var bot = await CreateUserAsync(0m, isBot: true);

        var result = await CreateController().RefillBot(Guid.Parse(bot.UserId), new RefillBotBody(target), default);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task RefillBot_WithoutTheInternalKey_IsUnauthorized()
    {
        var bot = await CreateUserAsync(0m, isBot: true);

        var result = await CreateController(apiKeyHeader: null).RefillBot(Guid.Parse(bot.UserId), new RefillBotBody(100m), default);

        result.Should().BeOfType<UnauthorizedResult>();
    }
}

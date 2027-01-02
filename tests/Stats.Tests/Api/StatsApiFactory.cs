using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Svara.Stats.Tests.Api;

/// <summary>
/// Hosts the real Stats API in memory: in-memory EF database, a fake clock, a test auth scheme,
/// and no RabbitMQ. Each instance has its own database.
/// </summary>
public sealed class StatsApiFactory : WebApplicationFactory<Program>
{
    public const string InternalKey = "test-internal-key";

    /// <summary>12:00 on Wednesday 6 January 2027 in Sofia (UTC+2).</summary>
    public static readonly DateTimeOffset Now = new(2027, 1, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly string _dbName = $"stats-test-{Guid.NewGuid()}";

    /// <summary>Host environment name. Not Development by default, so the internal key is enforced.</summary>
    public string EnvironmentName { get; init; } = "Testing";

    /// <summary>The configured <c>Stats:InternalApiKey</c>; null leaves it unset.</summary>
    public string? InternalApiKey { get; init; } = InternalKey;

    public FakeTimeProvider Time { get; } = new(Now);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        builder.UseSetting("RabbitMQ:Host", string.Empty);
        builder.UseSetting("Stats:InternalApiKey", InternalApiKey ?? string.Empty);

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme    = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

            var migration = services.FirstOrDefault(d => d.ImplementationType == typeof(MigrationHostedService));
            if (migration is not null)
                services.Remove(migration);

            // A dedicated EF service provider that knows only InMemory: Npgsql's services are
            // already in the app container and EF refuses two providers side by side.
            services.RemoveAll<DbContextOptions<StatsDbContext>>();
            var inMemoryEf = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<StatsDbContext>(options =>
                options.UseInMemoryDatabase(_dbName).UseInternalServiceProvider(inMemoryEf));

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }

    public async Task SeedAsync(Action<StatsSeed> seed)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StatsDbContext>();
        seed(new StatsSeed(db));
        await db.SaveChangesAsync();
    }
}

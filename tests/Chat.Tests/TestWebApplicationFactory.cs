using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;
using Svara.Chat.Application.Services;
using Svara.Chat.Infrastructure.Data;

namespace Svara.Chat.Tests;

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    // Unique per factory instance so tests in different classes don't share DB state.
    private readonly string _dbName = $"chat-test-{Guid.NewGuid()}";

    /// <summary>Who each table's participants are, as the Game service would answer.</summary>
    public FakeTableParticipantsProvider Participants { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            // Expose real server exceptions so test output shows the actual error.
            services.Configure<HubOptions>(o => o.EnableDetailedErrors = true);

            // Replace JWT Bearer with a test scheme that reads ?userId from query string.
            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme    = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

            // Remove MigrationHostedService so tests don't attempt a Postgres connection.
            var migrationDescriptor = services.FirstOrDefault(
                d => d.ImplementationType == typeof(MigrationHostedService));
            if (migrationDescriptor is not null)
                services.Remove(migrationDescriptor);

            // Replace Postgres ChatDbContext with InMemory.
            // We must remove the existing registration AND use a dedicated InternalServiceProvider
            // to avoid the "multiple database providers" exception that EF throws when both
            // Npgsql (from Program.cs) and InMemory extension services are in the same container.
            var dbDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<ChatDbContext>));
            if (dbDescriptor is not null)
                services.Remove(dbDescriptor);

            // Build a separate EF internal service provider that knows only InMemory.
            var inMemoryServices = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            services.AddDbContext<ChatDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                       .UseInternalServiceProvider(inMemoryServices));

            // Replace Redis with in-memory global message buffer — no Redis server required in tests.
            var multiplexer = services.FirstOrDefault(d => d.ServiceType == typeof(IConnectionMultiplexer));
            if (multiplexer is not null) services.Remove(multiplexer);

            var buffer = services.FirstOrDefault(d => d.ServiceType == typeof(IGlobalMessageBuffer));
            if (buffer is not null) services.Remove(buffer);

            services.AddSingleton<IGlobalMessageBuffer, InMemoryGlobalMessageBuffer>();

            // No Game service in tests: table-chat participants come from the fake.
            services.RemoveAll<ITableParticipantsProvider>();
            services.AddSingleton<ITableParticipantsProvider>(Participants);
        });
    }
}

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Svara.Game.Application.Services;

namespace Svara.Game.Tests;

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Prevent MassTransit from registering and attempting a RabbitMQ connection.
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RabbitMQ:Host"] = "" }));

        builder.ConfigureTestServices(services =>
        {
            // Expose real server exceptions so test output shows the actual error, not the generic fallback.
            services.Configure<HubOptions>(o => o.EnableDetailedErrors = true);

            // Replace JWT Bearer with a test scheme that reads ?playerId from query string.
            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme    = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

            // No Redis in tests. SpySessionService allows every join by default (same as the old
            // NoOp it replaces) but lets tests flip AllowJoin off to simulate "already at another
            // table" for reconnect/session-lock scenarios.
            services.AddSingleton<SpySessionService>();
            services.AddSingleton<ISessionService>(sp =>
                sp.GetRequiredService<SpySessionService>());

            // Same for the seat escrow: appsettings.Development.json points at the local stack's
            // Redis, and test seats must never land in it (the stack's Game would pay them out).
            services.AddSingleton<ISeatEscrowStore, Svara.Game.Infrastructure.InMemorySeatEscrowStore>();

            // Record chip deductions/credits for assertion in tests.
            services.AddSingleton<SpyChipsService>();
            services.AddSingleton<IIdentityChipsService>(sp =>
                sp.GetRequiredService<SpyChipsService>());

            // Capture published events for assertions; no RabbitMQ connection in tests.
            services.AddSingleton<SpyRoundEventPublisher>();
            services.AddSingleton<IRoundEventPublisher>(sp =>
                sp.GetRequiredService<SpyRoundEventPublisher>());

            // Record ended seat sessions (the bots metrics) for assertions.
            services.AddSingleton<SpySeatSessionRecorder>();
            services.AddSingleton<ISeatSessionRecorder>(sp =>
                sp.GetRequiredService<SpySeatSessionRecorder>());

            // Replace ShowdownService so tests can force a Svarka outcome.
            services.AddSingleton<SpyShowdownService>();
            services.AddSingleton<IShowdownService>(sp =>
                sp.GetRequiredService<SpyShowdownService>());
        });
    }
}


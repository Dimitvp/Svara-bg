using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Svara.Shared.Infrastructure.Logging;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Game.Tests.Application;

/// <summary>The activity dashboards count people only, so every hub call must say whether a bot made it.</summary>
public sealed class HubActivityLoggingFilterTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData(null, false)]
    public async Task InvokeMethodAsync_LogsWhetherTheCallerIsABot(string? botClaim, bool expected)
    {
        var logger = new PropertyCapturingLogger();
        var filter = new HubActivityLoggingFilter(logger);

        await filter.InvokeMethodAsync(InvocationBy(botClaim), _ => ValueTask.FromResult<object?>(null));

        logger.Properties.Should().Contain("IsBot", expected);
    }

    private static HubInvocationContext InvocationBy(string? botClaim)
    {
        var identity = new ClaimsIdentity([new Claim("sub", "player-1")]);
        if (botClaim is not null)
            identity.AddClaim(new Claim(ClaimsPrincipalExtensions.BotClaim, botClaim));

        var caller = Substitute.For<HubCallerContext>();
        caller.User.Returns(new ClaimsPrincipal(identity));
        caller.ConnectionId.Returns("connection-1");

        return new HubInvocationContext(
            caller, Substitute.For<IServiceProvider>(), Substitute.For<Hub>(),
            typeof(object).GetMethod(nameof(ToString))!, []);
    }

    private sealed class PropertyCapturingLogger : ILogger<HubActivityLoggingFilter>
    {
        public Dictionary<string, object?> Properties { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (state is not IEnumerable<KeyValuePair<string, object?>> properties) return;
            foreach (var (key, value) in properties)
                Properties[key] = value;
        }
    }
}

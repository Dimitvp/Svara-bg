using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using Svara.Shared.Infrastructure.RateLimiting;

namespace Svara.Chat.Tests.Infrastructure;

public sealed class HubRateLimitFilterTests
{
    private static readonly MethodInfo AnyHubMethod = typeof(object).GetMethod(nameof(ToString))!;
    private static readonly HubRateLimitOptions TwoPerMinute = new(2, TimeSpan.FromMinutes(1));

    private static HubCallerContext CallerWith(string connectionId)
    {
        var caller = Substitute.For<HubCallerContext>();
        caller.ConnectionId.Returns(connectionId);
        return caller;
    }

    private static ValueTask<object?> InvokeAsync(HubRateLimitFilter filter, HubCallerContext caller)
    {
        var context = new HubInvocationContext(
            caller, Substitute.For<IServiceProvider>(), Substitute.For<Hub>(), AnyHubMethod, []);
        return filter.InvokeMethodAsync(context, _ => ValueTask.FromResult<object?>("ok"));
    }

    [Fact]
    public async Task InvokeMethodAsync_WithinBudget_CallsTheHubMethod()
    {
        using var filter = new HubRateLimitFilter(TwoPerMinute);
        var caller = CallerWith("conn-1");

        (await InvokeAsync(filter, caller)).Should().Be("ok");
        (await InvokeAsync(filter, caller)).Should().Be("ok");
    }

    [Fact]
    public async Task InvokeMethodAsync_OverBudget_ThrowsHubException()
    {
        using var filter = new HubRateLimitFilter(TwoPerMinute);
        var caller = CallerWith("conn-1");
        await InvokeAsync(filter, caller);
        await InvokeAsync(filter, caller);

        var act = async () => await InvokeAsync(filter, caller);

        await act.Should().ThrowAsync<HubException>().WithMessage(HubRateLimitFilter.RejectionMessage);
    }

    [Fact]
    public async Task InvokeMethodAsync_KeepsASeparateBudgetPerConnection()
    {
        using var filter = new HubRateLimitFilter(TwoPerMinute);
        var spammer = CallerWith("conn-1");
        await InvokeAsync(filter, spammer);
        await InvokeAsync(filter, spammer);

        (await InvokeAsync(filter, CallerWith("conn-2"))).Should().Be("ok");
    }

    [Fact]
    public async Task OnDisconnectedAsync_ForgetsTheConnectionsBudget()
    {
        using var filter = new HubRateLimitFilter(TwoPerMinute);
        var caller = CallerWith("conn-1");
        await InvokeAsync(filter, caller);
        await InvokeAsync(filter, caller);

        await filter.OnDisconnectedAsync(
            new HubLifetimeContext(caller, Substitute.For<IServiceProvider>(), Substitute.For<Hub>()),
            exception: null,
            (_, _) => Task.CompletedTask);

        (await InvokeAsync(filter, caller)).Should().Be("ok");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Constructor_RejectsAnEmptyBudget(int permitLimit, int windowSeconds)
    {
        var act = () => new HubRateLimitFilter(new HubRateLimitOptions(permitLimit, TimeSpan.FromSeconds(windowSeconds)));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

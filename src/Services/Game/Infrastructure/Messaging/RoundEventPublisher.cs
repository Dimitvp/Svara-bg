using MassTransit;
using Svara.Game.Application.Services;
using Svara.Shared.IntegrationEvents;

namespace Svara.Game.Infrastructure.Messaging;

// IBus is Singleton in MassTransit — safe to consume from a Singleton publisher.
internal sealed class RoundEventPublisher : IRoundEventPublisher
{
    private readonly IBus _bus;

    public RoundEventPublisher(IBus bus) => _bus = bus;

    public Task PublishRoundCompletedAsync(RoundCompletedEvent evt, CancellationToken ct = default)
        => _bus.Publish(evt, ct);
}

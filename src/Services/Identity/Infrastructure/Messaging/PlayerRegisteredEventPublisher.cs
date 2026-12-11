using MassTransit;
using Svara.Identity.Application.Services;
using Svara.Shared.IntegrationEvents;

namespace Svara.Identity.Infrastructure.Messaging;

// IBus is Singleton in MassTransit, so it's safe to consume from a Singleton publisher.
internal sealed class PlayerRegisteredEventPublisher : IPlayerRegisteredEventPublisher
{
    private readonly IBus _bus;

    public PlayerRegisteredEventPublisher(IBus bus) => _bus = bus;

    public Task PublishAsync(PlayerRegisteredEvent evt, CancellationToken ct = default)
        => _bus.Publish(evt, ct);
}

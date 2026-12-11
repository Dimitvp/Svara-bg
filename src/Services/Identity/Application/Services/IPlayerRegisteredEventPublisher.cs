using Svara.Shared.IntegrationEvents;

namespace Svara.Identity.Application.Services;

public interface IPlayerRegisteredEventPublisher
{
    Task PublishAsync(PlayerRegisteredEvent evt, CancellationToken ct = default);
}

using Svara.Shared.IntegrationEvents;

namespace Svara.Game.Application.Services;

public interface IRoundEventPublisher
{
    Task PublishRoundCompletedAsync(RoundCompletedEvent evt, CancellationToken ct = default);
}

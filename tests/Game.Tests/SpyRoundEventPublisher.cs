using Svara.Game.Application.Services;
using Svara.Shared.IntegrationEvents;

namespace Svara.Game.Tests;

public sealed class SpyRoundEventPublisher : IRoundEventPublisher
{
    private readonly List<RoundCompletedEvent> _published = [];

    public IReadOnlyList<RoundCompletedEvent> Published => _published;

    public void Clear() => _published.Clear();

    public Task PublishRoundCompletedAsync(RoundCompletedEvent evt, CancellationToken ct = default)
    {
        _published.Add(evt);
        return Task.CompletedTask;
    }
}

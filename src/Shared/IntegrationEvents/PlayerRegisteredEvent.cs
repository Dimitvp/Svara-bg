namespace Svara.Shared.IntegrationEvents;

public record PlayerRegisteredEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PlayerId,
    string DisplayName);

using Svara.Shared.Domain.Enums;

namespace Svara.Shared.IntegrationEvents;

public record RoundCompletedEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid TableId,
    Guid RoundId,
    IReadOnlyList<ParticipantResult> Participants,
    decimal PotSize,
    bool WasSvarka,
    int SvarkaChainLength,
    ThreeSevensVariant ThreeSevensVariant,
    bool TwoSevensEnabled);

public record ParticipantResult(
    Guid PlayerId,
    string DisplayName,
    decimal ChipsIn,
    decimal ChipsOut,
    bool Folded,
    bool WentLight,
    CombinationType? Combination);

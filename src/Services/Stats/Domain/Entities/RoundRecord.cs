using Svara.Shared.Domain.Enums;

namespace Svara.Stats.Domain.Entities;

public sealed class RoundRecord
{
    public Guid RoundId { get; set; }
    public Guid TableId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public decimal PotSize { get; set; }
    public bool WasSvarka { get; set; }
    public int SvarkaChainLength { get; set; }
    public ThreeSevensVariant ThreeSevensVariant { get; set; }
    public bool TwoSevensEnabled { get; set; }

    public ICollection<RoundParticipant> Participants { get; set; } = [];
}

using Svara.Shared.Domain.Enums;

namespace Svara.Stats.Domain.Entities;

public sealed class RoundParticipant
{
    public Guid RoundId { get; set; }
    public Guid PlayerId { get; set; }

    public decimal ChipsIn { get; set; }
    public decimal ChipsOut { get; set; }
    public decimal NetChips { get; set; }

    public bool Folded { get; set; }
    public bool WentLight { get; set; }
    public CombinationType? Combination { get; set; }

    public RoundRecord Round { get; set; } = null!;
    public PlayerStats Player { get; set; } = null!;
}

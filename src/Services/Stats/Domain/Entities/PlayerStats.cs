using Svara.Shared.Domain.Enums;

namespace Svara.Stats.Domain.Entities;

public sealed class PlayerStats
{
    public Guid PlayerId { get; set; }
    public string DisplayName { get; set; } = string.Empty;

    public int TotalRounds { get; set; }
    public int TotalWins { get; set; }
    public int TotalFolds { get; set; }
    public int TotalLightBets { get; set; }
    public int TotalSvarkas { get; set; }

    public decimal TotalChipsIn { get; set; }
    public decimal TotalChipsOut { get; set; }
    public decimal NetChips { get; set; }

    public CombinationType? BestCombination { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastPlayedAt { get; set; }

    public ICollection<RoundParticipant> Participations { get; set; } = [];
}

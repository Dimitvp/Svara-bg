using Svara.Identity.Domain;

namespace Svara.Identity.Data;

/// <summary>
/// Audit record written every time the replenishment service grants chips to a player.
/// UserId mirrors the string PK used by ASP.NET Core Identity (AspNetUsers.Id).
/// </summary>
public sealed class ChipReplenishment
{
    public Guid     Id            { get; private set; }
    public string   UserId        { get; private set; } = null!;
    public decimal  AmountAdded   { get; private set; }
    public decimal  BalanceBefore { get; private set; }
    public decimal  BalanceAfter  { get; private set; }
    public ReplenishmentReason Reason { get; private set; }
    public DateTime TriggeredAt   { get; private set; }

    /// <summary>Free-text admin note — only ever set when <see cref="Reason"/> is
    /// <see cref="ReplenishmentReason.AdminAdjustment"/>; null for automated bonuses.</summary>
    public string?  Note          { get; private set; }

    private ChipReplenishment() { }

    public static ChipReplenishment Create(
        string   userId,
        decimal  balanceBefore,
        decimal  amountAdded,
        ReplenishmentReason reason,
        DateTime triggeredAt,
        string?  note = null)
        => new()
        {
            Id            = Guid.NewGuid(),
            UserId        = userId,
            BalanceBefore = balanceBefore,
            AmountAdded   = amountAdded,
            BalanceAfter  = balanceBefore + amountAdded,
            Reason        = reason,
            TriggeredAt   = triggeredAt,
            Note          = note,
        };
}

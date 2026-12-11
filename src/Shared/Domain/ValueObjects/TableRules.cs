using Svara.Shared.Domain.Enums;

namespace Svara.Shared.Domain.ValueObjects;

/// <summary>
/// Encapsulates all configurable rules for a Svara table.
/// Set by the table creator before the table opens — cannot change mid-session.
/// A Value Object — equality is based on the rule values, not identity.
/// </summary>
public sealed record TableRules
{
    public ThreeSevensVariant ThreeSevensVariant { get; }
    public bool TwoSevensEnabled { get; }
    public int MaxBlindCircles { get; }
    public decimal AnteAmount { get; }
    public int MaxPlayers { get; }
    /// <summary>Maximum chips a player may bring to the table. Null means no upper cap.</summary>
    public decimal? MaxBuyIn { get; }
    public CardRevealPolicy CardRevealPolicy { get; }
    /// <summary>Whether spectators (Кибик) may watch this table. Always true for house tables.</summary>
    public bool AllowKibik { get; }

    private TableRules(ThreeSevensVariant threeSevensVariant, bool twoSevensEnabled,
                       int maxBlindCircles, decimal anteAmount, int maxPlayers, decimal? maxBuyIn,
                       CardRevealPolicy cardRevealPolicy, bool allowKibik)
    {
        if (!Enum.IsDefined(cardRevealPolicy))
            throw new ArgumentException($"Невалидна стойност за CardRevealPolicy: {(int)cardRevealPolicy}.", nameof(cardRevealPolicy));
        if (!Enum.IsDefined(threeSevensVariant))
            throw new ArgumentException($"Невалидна стойност за ThreeSevensVariant: {(int)threeSevensVariant}.", nameof(threeSevensVariant));
        if (twoSevensEnabled && threeSevensVariant == ThreeSevensVariant.Standard)
            throw new ArgumentException(
                "Опцията 'Две седмици = 23 т.' не е съвместима с Вариант C (три обикновени седмици = 21 т.), " +
                "защото 2 седмици биха носили повече точки от 3.",
                nameof(twoSevensEnabled));
        if (maxBlindCircles is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(maxBlindCircles), "Максималният брой слепи кръга трябва да е 1 или 2.");
        if (anteAmount is <= 0 or > 1_000_000m)
            throw new ArgumentOutOfRangeException(nameof(anteAmount), "Антето трябва да е между 0.01 и 1,000,000.");
        if (maxPlayers is < 2 or > 9)
            throw new ArgumentOutOfRangeException(nameof(maxPlayers), "Максималният брой играчи трябва да е между 2 и 9.");
        if (maxBuyIn is not null && maxBuyIn <= anteAmount)
            throw new ArgumentOutOfRangeException(nameof(maxBuyIn), "Максималното купуване трябва да е по-голямо от антето.");

        ThreeSevensVariant = threeSevensVariant;
        TwoSevensEnabled   = twoSevensEnabled;
        MaxBlindCircles    = maxBlindCircles;
        AnteAmount         = anteAmount;
        MaxPlayers         = maxPlayers;
        MaxBuyIn           = maxBuyIn;
        CardRevealPolicy   = cardRevealPolicy;
        AllowKibik         = allowKibik;
    }

    public static TableRules Create(
        ThreeSevensVariant threeSevensVariant,
        bool twoSevensEnabled,
        int maxBlindCircles = 2,
        decimal anteAmount = 10m,
        int maxPlayers = 9,
        decimal? maxBuyIn = null,
        CardRevealPolicy cardRevealPolicy = CardRevealPolicy.AutoReveal,
        bool allowKibik = true)
        => new(threeSevensVariant, twoSevensEnabled, maxBlindCircles, anteAmount, maxPlayers, maxBuyIn, cardRevealPolicy, allowKibik);

    /// <summary>Default rules — Variant A, Two Sevens on, 2 blind circles, 10-chip ante, 9 max players, no buy-in cap, auto reveal, Кибик allowed.</summary>
    public static readonly TableRules Default =
        new(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true, maxBlindCircles: 2, anteAmount: 10m, maxPlayers: 9, maxBuyIn: null, cardRevealPolicy: CardRevealPolicy.AutoReveal, allowKibik: true);

    public override string ToString()
        => $"ThreeSevens={ThreeSevensVariant}, TwoSevens={TwoSevensEnabled}, MaxBlindCircles={MaxBlindCircles}, Ante={AnteAmount}, MaxPlayers={MaxPlayers}, MaxBuyIn={MaxBuyIn?.ToString() ?? "∞"}, AllowKibik={AllowKibik}";
}

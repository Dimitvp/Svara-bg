namespace Svara.Bots.Play;

/// <summary>
/// A bot's character: how strong a hand it wants before it plays, how often it raises and bluffs,
/// how readily it blinds and buys into a Svarka. Three bots at a table with three different styles
/// make a livelier table than three copies of one.
/// </summary>
/// <param name="StrongAt">Points from which a hand is played for a raise.</param>
/// <param name="GoodAt">Points from which a hand calls anything (and goes Светло when short).</param>
/// <param name="FairAt">Points from which a hand calls a moderate bet.</param>
/// <param name="StrongRaise">Chance to raise, rather than call, with a strong hand.</param>
/// <param name="GoodRaise">Chance to raise with a good hand.</param>
/// <param name="FairCallShare">The largest call, as a share of the stack, a fair hand pays.</param>
/// <param name="BluffRaise">Chance to raise a weak hand when checking is free.</param>
/// <param name="WeakCall">Chance to pay a tiny call (≤5% of the stack) with a weak hand.</param>
/// <param name="Blind">Chance to place the minimum blind while it is cheap.</param>
/// <param name="SvarkaJoin">Chance to buy into an affordable Svarka.</param>
/// <param name="RaiseSize">Multiplies the share of the pot a raise adds.</param>
internal sealed record BotStyle(
    string  Name,
    decimal StrongAt,
    decimal GoodAt,
    decimal FairAt,
    double  StrongRaise,
    double  GoodRaise,
    decimal FairCallShare,
    double  BluffRaise,
    double  WeakCall,
    double  Blind,
    double  SvarkaJoin,
    decimal RaiseSize)
{
    // Hand points: a lone card 7–11, a two-card flush up to 21, two aces 22, two sevens 23,
    // three of a kind rank × 3 (21–30), full flushes up to 32, three aces 33, three sevens up to 34.

    public static readonly BotStyle Balanced = new(
        "balanced", StrongAt: 27m, GoodAt: 22m, FairAt: 18m,
        StrongRaise: 0.6, GoodRaise: 0.2, FairCallShare: 0.2m,
        BluffRaise: 0.1, WeakCall: 0.3, Blind: 0.3, SvarkaJoin: 0.75, RaiseSize: 1m);

    /// <summary>Plays fewer hands, rarely raises or bluffs.</summary>
    public static readonly BotStyle Cautious = new(
        "cautious", StrongAt: 29m, GoodAt: 24m, FairAt: 20m,
        StrongRaise: 0.35, GoodRaise: 0.05, FairCallShare: 0.1m,
        BluffRaise: 0.02, WeakCall: 0.1, Blind: 0.1, SvarkaJoin: 0.5, RaiseSize: 0.8m);

    /// <summary>Plays more hands, raises and bluffs often, raises bigger.</summary>
    public static readonly BotStyle Aggressive = new(
        "aggressive", StrongAt: 25m, GoodAt: 20m, FairAt: 16m,
        StrongRaise: 0.85, GoodRaise: 0.45, FairCallShare: 0.35m,
        BluffRaise: 0.25, WeakCall: 0.5, Blind: 0.55, SvarkaJoin: 0.9, RaiseSize: 1.5m);

    /// <summary>
    /// The style of a table's bot by its place in the table's list: a mix at every table. The list's
    /// last bot is the first to make room for people, so the cautious one goes first.
    /// </summary>
    public static BotStyle ForSeat(int index) => (index % 3) switch
    {
        0 => Balanced,
        1 => Aggressive,
        _ => Cautious,
    };
}

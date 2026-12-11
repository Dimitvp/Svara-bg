namespace Svara.Game.Domain.ValueObjects;

/// <summary>Who already sat at a table when a player joined it: house bots, people, both or nobody.</summary>
public sealed record TableCompany(int Bots, int People)
{
    public static readonly TableCompany Nobody = new(0, 0);

    /// <summary>"alone", "bots", "people" or "mixed" — the categories the bots metrics compare.</summary>
    public string Kind => (Bots, People) switch
    {
        (0, 0) => "alone",
        (_, 0) => "bots",
        (0, _) => "people",
        _      => "mixed",
    };
}

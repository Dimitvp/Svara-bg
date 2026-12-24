using System.ComponentModel.DataAnnotations;

using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots;

/// <summary>The rules of a table the bots create themselves, like any player can from the lobby.</summary>
public sealed class CreatedTableOptions
{
    public ThreeSevensVariant ThreeSevensVariant { get; set; } = ThreeSevensVariant.SevensBeat;
    public bool TwoSevensEnabled { get; set; }

    public int MaxBlindCircles { get; set; } = 2;
    public decimal AnteAmount { get; set; } = 10m;
}

/// <summary>One table the bots keep alive, and the bot accounts that play there.</summary>
public sealed class BotTableOptions
{
    /// <summary>The table's name: table ids change on every Game start.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// Null for a house table, which Game creates. When set, the first of <see cref="Accounts"/>
    /// creates the table with these rules whenever it is missing.
    /// </summary>
    public CreatedTableOptions? Create { get; set; }

    /// <summary>The bots of this table, in the order they make room for people (the last leaves first).</summary>
    public List<string> Accounts { get; set; } = [];
}

/// <summary>
/// Configuration section "Bots". Off by default; when on, every URL and secret is required and the
/// service refuses to start without them.
/// </summary>
public sealed class BotOptions : IValidatableObject
{
    public const string SectionName = "Bots";

    public bool Enabled { get; set; }

    /// <summary>Identity base URL for <c>/connect/token</c> and the bot refill (inside Docker: http://identity:8080).</summary>
    public string? IdentityUrl { get; set; }

    /// <summary>Game base URL for <c>/tables</c> and <c>/gamehub</c> (inside Docker: http://game:8080).</summary>
    public string? GameUrl { get; set; }

    /// <summary>Secret of the <c>svara-bots</c> OpenIddict client (the same value Identity is given).</summary>
    public string? ClientSecret { get; set; }

    /// <summary>Password shared by every bot account (the same value Identity is given).</summary>
    public string? Password { get; set; }

    /// <summary>Identity's X-Internal-Key, for topping bot balances up before they buy in.</summary>
    public string? IdentityInternalKey { get; set; }

    /// <summary>
    /// Svara.Admin base URL (inside Docker: http://admin:8080) and its X-Internal-Key. With both set,
    /// the bots report their tables to the admin panel and follow the per-table limits admins set
    /// there; without them the bots play at full strength.
    /// </summary>
    public string? AdminUrl { get; set; }
    public string? AdminInternalKey { get; set; }

    public bool AdminSyncEnabled => !string.IsNullOrWhiteSpace(AdminUrl) && !string.IsNullOrWhiteSpace(AdminInternalKey);

    /// <summary>The tables the bots keep alive: house tables, and ones they create themselves.</summary>
    public List<BotTableOptions> Tables { get; set; } = [];

    /// <summary>Buy-in as a multiple of the table's ante.</summary>
    [Range(5, 1000)]
    public int BuyInAntes { get; set; } = 20;

    /// <summary>Before every buy-in a bot's account is topped up to this balance (never lowered).</summary>
    [Range(1, 1_000_000)]
    public decimal RefillTo { get; set; } = 100_000m;

    /// <summary>
    /// Minimum gap between two token requests from this service. Identity allows 5 per minute per
    /// IP on <c>/connect/token</c>, and every bot shares this container's IP.
    /// </summary>
    public TimeSpan LoginInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How often the tables are checked for people, to decide how many bots sit.</summary>
    public TimeSpan RosterPollInterval { get; set; } = TimeSpan.FromSeconds(5);

    public IEnumerable<string> AllAccounts => Tables.SelectMany(t => t.Accounts);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled) yield break;

        foreach (var (value, name) in new[]
                 {
                     (IdentityUrl, nameof(IdentityUrl)), (GameUrl, nameof(GameUrl)),
                     (ClientSecret, nameof(ClientSecret)), (Password, nameof(Password)),
                     (IdentityInternalKey, nameof(IdentityInternalKey)),
                 })
        {
            if (string.IsNullOrWhiteSpace(value))
                yield return new ValidationResult($"Bots:{name} is required when bots are enabled.", [name]);
        }

        if (Tables.Count == 0)
            yield return new ValidationResult("Bots:Tables needs at least one table.", [nameof(Tables)]);
        if (Tables.Any(t => string.IsNullOrWhiteSpace(t.Name) || t.Accounts.Count == 0))
            yield return new ValidationResult("Every Bots:Tables entry needs a Name and at least one account.", [nameof(Tables)]);

        foreach (var error in Tables.Where(t => t.Create is not null).Select(RulesError).OfType<string>())
            yield return new ValidationResult(error, [nameof(Tables)]);

        var accounts = AllAccounts.ToList();
        if (accounts.Count != accounts.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            yield return new ValidationResult("A bot account can play at one table only.", [nameof(Tables)]);
    }

    // Game would refuse the same rules when the bot tries to create the table; better to know at startup.
    private static string? RulesError(BotTableOptions table)
    {
        var rules = table.Create!;
        try
        {
            TableRules.Create(rules.ThreeSevensVariant, rules.TwoSevensEnabled, rules.MaxBlindCircles, rules.AnteAmount);
            return null;
        }
        catch (ArgumentException ex)
        {
            return $"Bots:Tables '{table.Name}' can't be created: {ex.Message}";
        }
    }
}

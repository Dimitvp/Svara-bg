namespace Svara.Bots.Play;

/// <summary>One thing a bot does on its turn. Amounts are what the hub method takes.</summary>
internal abstract record BotAction
{
    public sealed record Blind(decimal Amount) : BotAction;
    public sealed record EndBlind : BotAction;
    /// <summary>With nothing to call this is a check: the bot stays in.</summary>
    public sealed record Fold : BotAction;
    /// <summary>With nothing to call this is a check too.</summary>
    public sealed record Call : BotAction;
    /// <summary>The total the bot puts in now; must be above the call amount.</summary>
    public sealed record Raise(decimal Amount) : BotAction;
    public sealed record DeclareLight : BotAction;
}

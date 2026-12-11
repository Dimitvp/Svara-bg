namespace Svara.Bots.Play;

/// <summary>How a bot plays. Pure decisions — no SignalR, no clock — so they can be tested directly.</summary>
internal interface IBotStrategy
{
    /// <summary>The action for the bot's turn. Always one the context's legal actions allow.</summary>
    BotAction Decide(BotDecisionContext context);

    /// <summary>Whether a bot not in the tie buys into a Svarka for <paramref name="entryFee"/>.</summary>
    bool JoinSvarka(decimal entryFee, decimal chips);
}

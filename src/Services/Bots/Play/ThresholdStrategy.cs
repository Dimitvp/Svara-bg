using Svara.Bots.Game;
using Svara.Shared.Domain.Services;

namespace Svara.Bots.Play;

/// <summary>
/// Bets by the strength of the bot's own hand (Svara.Shared's <see cref="IHandScorer"/>, the same
/// scoring the server uses), weighed against what a call costs relative to its stack, with a little
/// randomness so it bluffs now and then and can't be read exactly. The numbers come from the bot's
/// <see cref="BotStyle"/>.
/// </summary>
internal sealed class ThresholdStrategy(IHandScorer scorer, Random random, BotStyle style) : IBotStrategy
{
    public ThresholdStrategy(IHandScorer scorer, Random random) : this(scorer, random, BotStyle.Balanced) { }

    public BotStyle Style => style;

    public BotAction Decide(BotDecisionContext context)
    {
        var options = context.Options;
        var chosen  = options.CanBlind || options.CanEndBlind
            ? DecideBlind(context)
            : DecideBet(context);
        return EnsureLegal(chosen, options);
    }

    public bool JoinSvarka(decimal entryFee, decimal chips) =>
        entryFee <= chips * 0.25m && Chance(style.SvarkaJoin);

    // Blind bets are placed without weighing the cards, like a player who bets before looking:
    // an occasional minimum blind while it is cheap, otherwise on to normal betting.
    private BotAction DecideBlind(BotDecisionContext context)
    {
        var options = context.Options;
        if (options.CanBlind && options.MinBlind <= context.Chips * 0.1m && Chance(style.Blind))
            return new BotAction.Blind(options.MinBlind);
        return new BotAction.EndBlind();
    }

    private BotAction DecideBet(BotDecisionContext context)
    {
        var options = context.Options;
        var score   = context.Hand is { Count: 3 } hand ? scorer.Score(hand, context.Rules).Score : 0m;

        // Can't cover the call: all in with cards shown, but only with a hand worth it.
        if (options.CanDeclareLight)
            return score >= style.GoodAt ? new BotAction.DeclareLight() : new BotAction.Fold();

        var call      = options.CallAmount;
        var callShare = context.Chips > 0 ? call / context.Chips : 1m;

        if (score >= style.StrongAt)
            return Chance(style.StrongRaise) ? Raise(context, potShare: 0.5m, stackCap: 0.6m) : new BotAction.Call();

        if (score >= style.GoodAt)
            return Chance(style.GoodRaise) ? Raise(context, potShare: 0.3m, stackCap: 0.3m) : new BotAction.Call();

        if (score >= style.FairAt)
            return call == 0 || callShare <= style.FairCallShare ? new BotAction.Call() : new BotAction.Fold();

        // Weak hand: check when it's free (now and then a bluff raise), otherwise mostly fold.
        if (call == 0)
            return Chance(style.BluffRaise) ? Raise(context, potShare: 0.3m, stackCap: 0.15m) : new BotAction.Call();
        return callShare <= 0.05m && Chance(style.WeakCall) ? new BotAction.Call() : new BotAction.Fold();
    }

    // Raise the call plus a share of the pot (at least the ante), capped at a share of the stack
    // and always inside the server's [MinRaise, MaxRaise]; whole chips where the range allows.
    private BotAction Raise(BotDecisionContext context, decimal potShare, decimal stackCap)
    {
        var options = context.Options;
        var target  = options.CallAmount + Math.Max(context.Ante, context.Pot * potShare * style.RaiseSize);
        target      = Math.Min(target, Math.Max(options.MinRaise, context.Chips * stackCap));
        var amount  = Math.Clamp(Math.Ceiling(target), options.MinRaise, Math.Max(options.MinRaise, options.MaxRaise));
        return new BotAction.Raise(amount);
    }

    private bool Chance(double probability) => random.NextDouble() < probability;

    /// <summary>
    /// The server's legal actions have the last word. A raise it doesn't allow (the stack only
    /// covers the call) becomes a call; any other choice it doesn't allow becomes the cheapest
    /// legal one — a free check, then a fold, then ending the blind phase.
    /// </summary>
    internal static BotAction EnsureLegal(BotAction action, LegalActionsView options)
    {
        var legal = action switch
        {
            BotAction.Blind blind => options.CanBlind && blind.Amount >= options.MinBlind && blind.Amount <= options.MaxBlind,
            BotAction.EndBlind    => options.CanEndBlind,
            BotAction.Fold        => options.CanFold,
            BotAction.Call        => options.CanCall,
            BotAction.Raise raise => options.CanRaise && raise.Amount >= options.MinRaise && raise.Amount <= options.MaxRaise,
            BotAction.DeclareLight => options.CanDeclareLight,
            _ => false,
        };
        if (legal) return action;

        if (action is BotAction.Raise && options.CanCall) return new BotAction.Call();
        if (options.CanCall && options.CallAmount == 0) return new BotAction.Call();
        if (options.CanFold)     return new BotAction.Fold();
        if (options.CanEndBlind) return new BotAction.EndBlind();
        return new BotAction.Fold();
    }
}

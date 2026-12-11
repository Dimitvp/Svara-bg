using Svara.Bots.Game;
using Svara.Bots.Play;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots.Tests;

public sealed class ThresholdStrategyTests
{
    private static readonly TableRules Rules = TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: false);

    /// <summary>Random whose NextDouble always returns the same value, to pin the strategy's dice.</summary>
    private sealed class FixedRandom(double value) : Random
    {
        public override double NextDouble() => value;
    }

    private static ThresholdStrategy Strategy(double dice) => new(new HandScorer(), new FixedRandom(dice));

    private static readonly LegalActionsView None = new(
        false, 0, 0, false, false, false, 0, false, 0, 0, false);

    private static LegalActionsView Betting(decimal call, decimal chips) => None with
    {
        CanFold = true, CanCall = chips >= call, CallAmount = call,
        CanRaise = chips >= call + 0.01m, MinRaise = call + 0.01m, MaxRaise = chips,
    };

    private static IReadOnlyList<Card> Hand(params (Suit Suit, Rank Rank)[] cards) =>
        cards.Select(c => Card.Of(c.Suit, c.Rank)).ToList();

    private static readonly IReadOnlyList<Card> ThreeAces =
        Hand((Suit.Hearts, Rank.Ace), (Suit.Spades, Rank.Ace), (Suit.Diamonds, Rank.Ace));        // 33
    private static readonly IReadOnlyList<Card> TwoAces =
        Hand((Suit.Hearts, Rank.Ace), (Suit.Spades, Rank.Ace), (Suit.Diamonds, Rank.Eight));      // 22
    private static readonly IReadOnlyList<Card> Junk =
        Hand((Suit.Hearts, Rank.Eight), (Suit.Spades, Rank.Nine), (Suit.Diamonds, Rank.Ten));     // 10

    private static BotDecisionContext Context(IReadOnlyList<Card>? hand, LegalActionsView options,
                                              decimal chips = 190m, decimal pot = 60m, string phase = "NormalBet") =>
        new(phase, hand, Rules, options, chips, pot, Ante: 10m);

    [Fact]
    public void A_Strong_Hand_Raises_Within_The_Legal_Range()
    {
        var action = Strategy(dice: 0.1).Decide(Context(ThreeAces, Betting(call: 20m, chips: 190m)));

        var raise = action.Should().BeOfType<BotAction.Raise>().Subject;
        raise.Amount.Should().BeInRange(20.01m, 190m);
    }

    [Fact]
    public void A_Strong_Hand_Sometimes_Just_Calls()
        => Strategy(dice: 0.9).Decide(Context(ThreeAces, Betting(20m, 190m))).Should().BeOfType<BotAction.Call>();

    [Fact]
    public void A_Good_Hand_Calls_Even_A_Big_Bet()
        => Strategy(dice: 0.9).Decide(Context(TwoAces, Betting(call: 150m, chips: 190m))).Should().BeOfType<BotAction.Call>();

    [Fact]
    public void A_Weak_Hand_Folds_To_A_Real_Bet()
        => Strategy(dice: 0.9).Decide(Context(Junk, Betting(call: 40m, chips: 190m))).Should().BeOfType<BotAction.Fold>();

    [Fact]
    public void A_Weak_Hand_Checks_When_It_Is_Free()
        => Strategy(dice: 0.9).Decide(Context(Junk, Betting(call: 0m, chips: 190m))).Should().BeOfType<BotAction.Call>();

    [Fact]
    public void A_Weak_Hand_Bluff_Raises_Now_And_Then_When_It_Is_Free()
        => Strategy(dice: 0.05).Decide(Context(Junk, Betting(call: 0m, chips: 190m))).Should().BeOfType<BotAction.Raise>();

    [Fact]
    public void A_Short_Stack_Goes_Light_Only_With_A_Hand_Worth_It()
    {
        var shortStack = None with { CanFold = true, CallAmount = 50m, MinRaise = 50.01m, MaxRaise = 20m, CanDeclareLight = true };

        Strategy(0.5).Decide(Context(TwoAces, shortStack, chips: 20m)).Should().BeOfType<BotAction.DeclareLight>();
        Strategy(0.5).Decide(Context(Junk,    shortStack, chips: 20m)).Should().BeOfType<BotAction.Fold>();
    }

    [Fact]
    public void Blind_Betting_Is_An_Occasional_Minimum_Blind_Otherwise_Ends_It()
    {
        var blind = None with { CanBlind = true, MinBlind = 10m, MaxBlind = 190m, CanEndBlind = true };

        Strategy(0.1).Decide(Context(Junk, blind, phase: "BlindBet")).Should().Be(new BotAction.Blind(10m));
        Strategy(0.9).Decide(Context(Junk, blind, phase: "BlindBet")).Should().BeOfType<BotAction.EndBlind>();
    }

    [Fact]
    public void A_Raise_The_Server_Does_Not_Allow_Becomes_A_Call()
    {
        var stackEqualsCall = Betting(call: 50m, chips: 50m); // CanRaise false

        Strategy(0.1).Decide(Context(ThreeAces, stackEqualsCall, chips: 50m)).Should().BeOfType<BotAction.Call>();
    }

    [Theory]
    [InlineData(20, 190, 0.5, true)]
    [InlineData(20, 190, 0.9, false)] // the dice say no
    [InlineData(80, 190, 0.1, false)] // more than a quarter of the stack
    public void Joins_A_Svarka_When_The_Fee_Is_Affordable(decimal fee, decimal chips, double dice, bool joins)
        => Strategy(dice).JoinSvarka(fee, chips).Should().Be(joins);
}

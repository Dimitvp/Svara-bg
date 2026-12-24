using Svara.Bots.Game;
using Svara.Bots.Play;
using Svara.Game.Domain.Entities;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots.Tests;

/// <summary>The three bot characters really play differently.</summary>
public sealed class BotStyleTests
{
    private static readonly TableRules Rules  = TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: false);
    private static readonly HandScorer Scorer = new();

    private sealed class FixedRandom(double value) : Random
    {
        public override double NextDouble() => value;
    }

    private static LegalActionsView Betting(decimal call, decimal chips) => new(
        false, 0, 0, false, CanFold: true, CanCall: chips >= call, CallAmount: call,
        CanRaise: chips >= call + 0.01m, MinRaise: call + 0.01m, MaxRaise: chips, CanDeclareLight: false);

    [Fact]
    public void Every_Table_Gets_A_Mix_Of_Styles()
    {
        BotStyle.ForSeat(0).Should().Be(BotStyle.Balanced);
        BotStyle.ForSeat(1).Should().Be(BotStyle.Aggressive);
        BotStyle.ForSeat(2).Should().Be(BotStyle.Cautious);
        BotStyle.ForSeat(3).Should().Be(BotStyle.Balanced);
        BotStyle.ForSeat(4).Should().Be(BotStyle.Aggressive);
    }

    // A♥ 9♥ + 8♠ is a two-card flush of 20 points, facing a call of 30% of the stack.
    [Theory]
    [InlineData("aggressive", typeof(BotAction.Call))]
    [InlineData("balanced",   typeof(BotAction.Fold))]
    [InlineData("cautious",   typeof(BotAction.Fold))]
    public void A_Middling_Hand_Facing_A_Real_Bet(string style, Type expected)
    {
        var strategy = new ThresholdStrategy(Scorer, new FixedRandom(0.9), Named(style));
        var hand     = new[] { Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Hearts, Rank.Nine), Card.Of(Suit.Spades, Rank.Eight) };

        var action = strategy.Decide(new BotDecisionContext("NormalBet", hand, Rules, Betting(60m, 200m), 200m, 90m, 10m));

        action.Should().BeOfType(expected);
    }

    [Fact]
    public void Over_Many_Hands_Aggressive_Raises_Most_And_Cautious_Least()
    {
        var rates = new[] { BotStyle.Cautious, BotStyle.Balanced, BotStyle.Aggressive }
            .Select(style => RaiseRate(style, seed: 7))
            .ToList();

        rates.Should().BeInAscendingOrder();
        rates[2].Should().BeGreaterThan(rates[0] * 2, "the characters must be noticeably different at the table");
    }

    private static double RaiseRate(BotStyle style, int seed)
    {
        var random   = new Random(seed);
        var strategy = new ThresholdStrategy(Scorer, random, style);
        var raises   = 0;
        const int Hands = 5000;

        for (var i = 0; i < Hands; i++)
        {
            var seat = new Seat(PlayerId.New(), 0, 200m);
            seat.ReceiveHand(Deck.Shuffled().DealHand());
            var call   = random.Next(0, 3) * 10m; // free, 10 or 20 to call
            var action = strategy.Decide(new BotDecisionContext("NormalBet", seat.Hand, Rules, Betting(call, 190m), 190m, 40m, 10m));
            if (action is BotAction.Raise) raises++;
        }
        return raises / (double)Hands;
    }

    private static BotStyle Named(string name) =>
        new[] { BotStyle.Balanced, BotStyle.Cautious, BotStyle.Aggressive }.Single(s => s.Name == name);
}

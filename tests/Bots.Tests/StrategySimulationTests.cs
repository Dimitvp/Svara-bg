using Svara.Bots.Game;
using Svara.Bots.Play;
using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots.Tests;

/// <summary>
/// Bots play thousands of hands against Game's own <see cref="Round"/>, with the legal actions it
/// computes (B1): the strategy must never choose a move the server refuses — across blind betting,
/// raises, short stacks, Светло and every table variant.
/// </summary>
public sealed class StrategySimulationTests
{
    private static readonly HandScorer Scorer = new();

    private static LegalActionsView ViewOf(LegalActions a) => new(
        a.CanBlind, a.MinBlind, a.MaxBlind, a.CanEndBlind, a.CanFold, a.CanCall, a.CallAmount,
        a.CanRaise, a.MinRaise, a.MaxRaise, a.CanDeclareLight);

    public static TheoryData<ThreeSevensVariant, bool, string> Variants()
    {
        var data = new TheoryData<ThreeSevensVariant, bool, string>();
        foreach (var style in new[] { "balanced", "cautious", "aggressive" })
        {
            data.Add(ThreeSevensVariant.SevensBeat, true,  style);
            data.Add(ThreeSevensVariant.SevensBeat, false, style);
            data.Add(ThreeSevensVariant.AcesBeat,   true,  style);
            data.Add(ThreeSevensVariant.Standard,   false, style);
        }
        return data;
    }

    private static BotStyle StyleNamed(string name) =>
        new[] { BotStyle.Balanced, BotStyle.Cautious, BotStyle.Aggressive }.Single(s => s.Name == name);

    [Theory]
    [MemberData(nameof(Variants))]
    public void Bots_Never_Make_A_Move_The_Server_Refuses(ThreeSevensVariant variant, bool twoSevens, string style)
    {
        var rules    = TableRules.Create(variant, twoSevens);
        var showdown = new ShowdownService(Scorer);
        var random   = new Random(20260926 + (int)variant * 2 + (twoSevens ? 1 : 0));
        var strategy = new ThresholdStrategy(Scorer, random, StyleNamed(style));
        var moves    = 0;

        for (var hand = 0; hand < 1500; hand++)
        {
            // Stacks from barely above the ante to deep, so short-stack and Светло paths come up.
            var seats = Enumerable.Range(0, random.Next(2, 6))
                .Select(i => new Seat(PlayerId.New(), i, random.Next(12, 400)))
                .ToList();
            var round = Round.Begin(dealerPosition: random.Next(seats.Count), seats, rules, showdown);
            round.CollectAntes(seats, rules.AnteAmount);
            round.DealCards(seats);
            round.SkipBlindPhaseIfAnyZeroChip();

            for (var step = 0; step < 200 && round.CurrentActorId is { } actorId; step++)
            {
                if (round.AutoWinnerId is not null || round.IsBettingComplete) break;

                var seat  = seats.Single(s => s.PlayerId == actorId);
                var legal = round.GetLegalActions(actorId);
                if (legal == LegalActions.None) break; // e.g. a 0-chip actor the hub would auto-Светло

                var context = new BotDecisionContext(
                    round.Phase.ToString(), seat.Hand, rules, ViewOf(legal), seat.Chips, round.Pot.Total, rules.AnteAmount);
                var action = strategy.Decide(context);

                var play = () => Apply(round, seat, action, rules);
                play.Should().NotThrow($"hand {hand}, step {step}: {action} with {legal}");
                moves++;
            }
        }

        moves.Should().BeGreaterThan(5000, "the simulation must actually exercise the strategy");
    }

    private static void Apply(Round round, Seat seat, BotAction action, TableRules rules)
    {
        switch (action)
        {
            case BotAction.Blind blind: round.PlaceBlindBet(seat, blind.Amount); break;
            case BotAction.EndBlind:    round.EndBlindBetting(seat.PlayerId); break;
            case BotAction.Fold:        round.PlaceBet(seat, BetAction.Fold, 0m); break;
            case BotAction.Call:        round.PlaceBet(seat, BetAction.Call, 0m); break;
            case BotAction.Raise raise: round.PlaceBet(seat, BetAction.Raise, raise.Amount); break;
            case BotAction.DeclareLight:
                round.DeclareLightBet(seat);
                round.ResolveSvetloOutcome(seat.PlayerId, rules);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }
    }
}

using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.Services;
using Svara.Shared.IntegrationEvents;

namespace Svara.Game.Application.Services;

/// <summary>
/// Builds the <see cref="RoundCompletedEvent"/> published to Stats after a round resolves.
/// Single source of truth shared by the normal showdown path (<see cref="RoundCompletionService"/>)
/// and the Svetlo paths in the hub, so the participant projection stays in sync.
/// House bots are left out: they never reach Stats or its leaderboards. A hand played only by
/// bots produces no event at all (null).
/// </summary>
internal static class RoundCompletedEventFactory
{
    public static RoundCompletedEvent? Create(
        Table table, Round round, ShowdownResult result, int svarkaChainLength, IHandScorer handScorer)
    {
        var participants = table.Seats.Where(s => !s.IsBot).Select(s =>
        {
            var combination = s.Hand is not null && s.Status != SeatStatus.Folded
                ? handScorer.Score(s.Hand, table.Rules).Type
                : (CombinationType?)null;

            return new ParticipantResult(
                PlayerId:    s.PlayerId.Value,
                DisplayName: s.DisplayName,
                ChipsIn:     s.ChipsWagered,
                ChipsOut:    result.Winners.Contains(s.PlayerId)
                                 ? Math.Round(round.Pot.Total / result.Winners.Count, 2, MidpointRounding.AwayFromZero)
                                 : 0m,
                Folded:      s.Status == SeatStatus.Folded,
                WentLight:   s.Status == SeatStatus.Light,
                Combination: combination);
        }).ToList();

        if (participants.Count == 0) return null;

        return new RoundCompletedEvent(
            EventId:             Guid.NewGuid(),
            OccurredAt:          DateTimeOffset.UtcNow,
            TableId:             table.Id.Value,
            RoundId:             round.RoundId,
            Participants:        participants,
            PotSize:             round.Pot.Total,
            WasSvarka:           svarkaChainLength > 0,
            SvarkaChainLength:   svarkaChainLength,
            ThreeSevensVariant:  table.Rules.ThreeSevensVariant,
            TwoSevensEnabled:    table.Rules.TwoSevensEnabled);
    }
}

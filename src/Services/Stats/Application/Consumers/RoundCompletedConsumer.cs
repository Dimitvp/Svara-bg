using MassTransit;
using Microsoft.EntityFrameworkCore;
using Svara.Shared.IntegrationEvents;
using Svara.Stats.Domain.Entities;
using Svara.Stats.Infrastructure.Data;

namespace Svara.Stats.Application.Consumers;

public sealed class RoundCompletedConsumer : IConsumer<RoundCompletedEvent>
{
    private readonly StatsDbContext                  _db;
    private readonly ILogger<RoundCompletedConsumer> _logger;

    public RoundCompletedConsumer(StatsDbContext db, ILogger<RoundCompletedConsumer> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<RoundCompletedEvent> context)
    {
        var evt = context.Message;
        var ct  = context.CancellationToken;
        try
        {
            if (await _db.ProcessedEvents.AnyAsync(e => e.EventId == evt.EventId, ct))
                return;

            foreach (var p in evt.Participants)
            {
                var stats = await _db.PlayerStats.FindAsync([p.PlayerId], ct);
                if (stats is null)
                {
                    stats = new PlayerStats
                    {
                        PlayerId    = p.PlayerId,
                        DisplayName = p.DisplayName,
                        CreatedAt   = evt.OccurredAt,
                    };
                    _db.PlayerStats.Add(stats);
                }
                else
                {
                    stats.DisplayName = p.DisplayName;
                }

                stats.TotalRounds++;
                if (p.ChipsOut > 0)   stats.TotalWins++;
                if (p.Folded)          stats.TotalFolds++;
                if (p.WentLight)       stats.TotalLightBets++;
                if (evt.WasSvarka)     stats.TotalSvarkas++;

                stats.TotalChipsIn  += p.ChipsIn;
                stats.TotalChipsOut += p.ChipsOut;
                stats.NetChips       = stats.TotalChipsOut - stats.TotalChipsIn;

                if (p.Combination.HasValue &&
                    (stats.BestCombination is null ||
                     p.Combination.Value > stats.BestCombination.Value))
                    stats.BestCombination = p.Combination;

                stats.LastPlayedAt = evt.OccurredAt;
            }

            _db.RoundRecords.Add(new RoundRecord
            {
                RoundId              = evt.RoundId,
                TableId              = evt.TableId,
                OccurredAt           = evt.OccurredAt,
                PotSize              = evt.PotSize,
                WasSvarka            = evt.WasSvarka,
                SvarkaChainLength    = evt.SvarkaChainLength,
                ThreeSevensVariant   = evt.ThreeSevensVariant,
                TwoSevensEnabled     = evt.TwoSevensEnabled,
            });

            foreach (var p in evt.Participants)
            {
                _db.RoundParticipants.Add(new RoundParticipant
                {
                    RoundId     = evt.RoundId,
                    PlayerId    = p.PlayerId,
                    ChipsIn     = p.ChipsIn,
                    ChipsOut    = p.ChipsOut,
                    NetChips    = p.ChipsOut - p.ChipsIn,
                    Folded      = p.Folded,
                    WentLight   = p.WentLight,
                    Combination = p.Combination
                });
            }

            _db.ProcessedEvents.Add(new ProcessedEvent
            {
                EventId     = evt.EventId,
                ProcessedAt = DateTimeOffset.UtcNow
            });

            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to process RoundCompletedEvent — EventId {EventId}, TableId {TableId}, RoundId {RoundId}",
                evt.EventId, evt.TableId, evt.RoundId);
            throw;
        }
    }
}

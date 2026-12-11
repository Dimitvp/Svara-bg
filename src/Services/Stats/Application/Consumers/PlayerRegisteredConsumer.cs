using MassTransit;
using Microsoft.EntityFrameworkCore;
using Svara.Shared.IntegrationEvents;
using Svara.Stats.Domain.Entities;
using Svara.Stats.Infrastructure.Data;

namespace Svara.Stats.Application.Consumers;

public sealed class PlayerRegisteredConsumer : IConsumer<PlayerRegisteredEvent>
{
    private readonly StatsDbContext                   _db;
    private readonly ILogger<PlayerRegisteredConsumer> _logger;

    public PlayerRegisteredConsumer(StatsDbContext db, ILogger<PlayerRegisteredConsumer> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PlayerRegisteredEvent> context)
    {
        var evt = context.Message;
        var ct  = context.CancellationToken;
        try
        {
            if (await _db.ProcessedEvents.AnyAsync(e => e.EventId == evt.EventId, ct))
                return;

            var existing = await _db.PlayerStats.FindAsync([evt.PlayerId], ct);
            if (existing is null)
            {
                _db.PlayerStats.Add(new PlayerStats
                {
                    PlayerId    = evt.PlayerId,
                    DisplayName = evt.DisplayName,
                    CreatedAt   = evt.OccurredAt,
                });
            }
            else
            {
                // Pre-seeded by RoundCompletedConsumer with DisplayName="Unknown" — update it.
                existing.DisplayName = evt.DisplayName;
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
                "Failed to process PlayerRegisteredEvent — EventId {EventId}, PlayerId {PlayerId}",
                evt.EventId, evt.PlayerId);
            throw;
        }
    }
}

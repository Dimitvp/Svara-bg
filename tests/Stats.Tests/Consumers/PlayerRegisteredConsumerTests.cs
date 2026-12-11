namespace Svara.Stats.Tests.Consumers;

public sealed class PlayerRegisteredConsumerTests
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    private StatsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<StatsDbContext>()
            .UseInMemoryDatabase(_dbName)
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static ConsumeContext<PlayerRegisteredEvent> BuildContext(PlayerRegisteredEvent evt)
    {
        var ctx = Substitute.For<ConsumeContext<PlayerRegisteredEvent>>();
        ctx.Message.Returns(evt);
        ctx.CancellationToken.Returns(CancellationToken.None);
        return ctx;
    }

    private static PlayerRegisteredEvent BuildEvent(Guid? playerId = null, string displayName = "Alice") =>
        new(EventId: Guid.NewGuid(), OccurredAt: DateTimeOffset.UtcNow,
            PlayerId: playerId ?? Guid.NewGuid(), DisplayName: displayName);

    [Fact]
    public async Task Consume_Creates_PlayerStats_Row()
    {
        await using var db = CreateDb();
        var consumer = new PlayerRegisteredConsumer(db, NullLogger<PlayerRegisteredConsumer>.Instance);
        var evt      = BuildEvent(displayName: "Alice");

        await consumer.Consume(BuildContext(evt));

        var stats = await db.PlayerStats.FindAsync(evt.PlayerId);
        stats.Should().NotBeNull();
        stats!.DisplayName.Should().Be("Alice");
        stats.TotalRounds.Should().Be(0);
    }

    [Fact]
    public async Task Consume_UpdatesDisplayName_WhenRowPreSeededByRoundCompleted()
    {
        await using var db = CreateDb();
        var playerId = Guid.NewGuid();

        // Simulate RoundCompletedConsumer pre-seeding with "Unknown"
        db.PlayerStats.Add(new PlayerStats { PlayerId = playerId, DisplayName = "Unknown" });
        await db.SaveChangesAsync();

        var consumer = new PlayerRegisteredConsumer(db, NullLogger<PlayerRegisteredConsumer>.Instance);
        await consumer.Consume(BuildContext(BuildEvent(playerId: playerId, displayName: "Bob")));

        var stats = await db.PlayerStats.FindAsync(playerId);
        stats!.DisplayName.Should().Be("Bob");
    }

    [Fact]
    public async Task Consume_IsIdempotent_WhenSameEventDeliveredTwice()
    {
        await using var db = CreateDb();
        var consumer = new PlayerRegisteredConsumer(db, NullLogger<PlayerRegisteredConsumer>.Instance);
        var evt      = BuildEvent();
        var ctx      = BuildContext(evt);

        await consumer.Consume(ctx);
        await consumer.Consume(ctx);

        (await db.PlayerStats.CountAsync()).Should().Be(1);
        (await db.ProcessedEvents.CountAsync()).Should().Be(1);
    }
}

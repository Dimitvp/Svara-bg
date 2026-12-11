namespace Svara.Stats.Tests.Consumers;

public sealed class RoundCompletedConsumerTests
{
    // Each test gets its own isolated in-memory database.
    private readonly string _dbName = Guid.NewGuid().ToString();

    private StatsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<StatsDbContext>()
            .UseInMemoryDatabase(_dbName)
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static ConsumeContext<RoundCompletedEvent> BuildContext(RoundCompletedEvent evt)
    {
        var ctx = Substitute.For<ConsumeContext<RoundCompletedEvent>>();
        ctx.Message.Returns(evt);
        ctx.CancellationToken.Returns(CancellationToken.None);
        return ctx;
    }

    private static RoundCompletedEvent BuildEvent(
        Guid? eventId  = null,
        Guid? winnerId = null,
        Guid? loserId  = null,
        decimal potSize = 20m,
        decimal ante    = 10m)
    {
        var w = winnerId ?? Guid.NewGuid();
        var l = loserId  ?? Guid.NewGuid();
        return new RoundCompletedEvent(
            EventId:           eventId ?? Guid.NewGuid(),
            OccurredAt:        DateTimeOffset.UtcNow,
            TableId:           Guid.NewGuid(),
            RoundId:           Guid.NewGuid(),
            Participants:
            [
                new ParticipantResult(w, DisplayName: "Winner", ChipsIn: ante, ChipsOut: potSize, Folded: false, WentLight: false, Combination: CombinationType.Flush),
                new ParticipantResult(l, DisplayName: "Loser",  ChipsIn: ante, ChipsOut: 0m,      Folded: true,  WentLight: false, Combination: null),
            ],
            PotSize:           potSize,
            WasSvarka:         false,
            SvarkaChainLength: 0,
            ThreeSevensVariant: ThreeSevensVariant.SevensBeat,
            TwoSevensEnabled:   true);
    }

    // ── Happy path ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Consume_Inserts_RoundRecord_PlayerStats_And_Participants()
    {
        await using var db = CreateDb();
        var consumer = new RoundCompletedConsumer(db, NullLogger<RoundCompletedConsumer>.Instance);

        await consumer.Consume(BuildContext(BuildEvent()));

        (await db.RoundRecords.CountAsync()).Should().Be(1);
        (await db.RoundParticipants.CountAsync()).Should().Be(2);
        (await db.PlayerStats.CountAsync()).Should().Be(2);
        (await db.ProcessedEvents.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Consume_Aggregates_Winner_Stats_Correctly()
    {
        await using var db = CreateDb();
        var consumer = new RoundCompletedConsumer(db, NullLogger<RoundCompletedConsumer>.Instance);
        var winnerId = Guid.NewGuid();
        var loserId  = Guid.NewGuid();

        await consumer.Consume(BuildContext(BuildEvent(winnerId: winnerId, loserId: loserId, potSize: 20m, ante: 10m)));

        var winner = await db.PlayerStats.FindAsync(winnerId);
        var loser  = await db.PlayerStats.FindAsync(loserId);

        winner!.TotalRounds.Should().Be(1);
        winner.TotalWins.Should().Be(1);
        winner.TotalFolds.Should().Be(0);
        winner.NetChips.Should().Be(10m);          // won 20, paid 10 ante
        winner.BestCombination.Should().Be(CombinationType.Flush);

        loser!.TotalRounds.Should().Be(1);
        loser.TotalWins.Should().Be(0);
        loser.TotalFolds.Should().Be(1);
        loser.NetChips.Should().Be(-10m);           // lost 10 ante
        loser.BestCombination.Should().BeNull();    // folded before showdown
    }

    [Fact]
    public async Task Consume_UpdatesBestCombination_WhenBetterHandSeen()
    {
        await using var db = CreateDb();
        var consumer  = new RoundCompletedConsumer(db, NullLogger<RoundCompletedConsumer>.Instance);
        var playerId  = Guid.NewGuid();
        var otherId   = Guid.NewGuid();

        // First round: player wins with Flush
        var firstEvt = BuildEvent(winnerId: playerId, loserId: otherId);
        await consumer.Consume(BuildContext(firstEvt));

        // Second round: same player wins with ThreeAces (better)
        var secondEvt = new RoundCompletedEvent(
            EventId:           Guid.NewGuid(),
            OccurredAt:        DateTimeOffset.UtcNow,
            TableId:           Guid.NewGuid(),
            RoundId:           Guid.NewGuid(),
            Participants:
            [
                new ParticipantResult(playerId, DisplayName: "Player", ChipsIn: 10m, ChipsOut: 20m, Folded: false, WentLight: false, Combination: CombinationType.ThreeAces),
                new ParticipantResult(otherId,  DisplayName: "Other",  ChipsIn: 10m, ChipsOut: 0m,  Folded: true,  WentLight: false, Combination: null),
            ],
            PotSize: 20m, WasSvarka: false, SvarkaChainLength: 0,
            ThreeSevensVariant: ThreeSevensVariant.SevensBeat, TwoSevensEnabled: true);

        await consumer.Consume(BuildContext(secondEvt));

        var stats = await db.PlayerStats.FindAsync(playerId);
        stats!.BestCombination.Should().Be(CombinationType.ThreeAces);
        stats.TotalRounds.Should().Be(2);
        stats.TotalWins.Should().Be(2);
    }

    // ── Idempotency ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Consume_IsIdempotent_WhenSameEventDeliveredTwice()
    {
        await using var db = CreateDb();
        var consumer = new RoundCompletedConsumer(db, NullLogger<RoundCompletedConsumer>.Instance);
        var evt      = BuildEvent();
        var ctx      = BuildContext(evt);

        await consumer.Consume(ctx);
        await consumer.Consume(ctx); // duplicate delivery

        (await db.RoundRecords.CountAsync()).Should().Be(1);
        (await db.PlayerStats.CountAsync()).Should().Be(2);
        (await db.PlayerStats.SumAsync(p => p.TotalRounds)).Should().Be(2); // 1 per player, not doubled
        (await db.ProcessedEvents.CountAsync()).Should().Be(1);
    }
}

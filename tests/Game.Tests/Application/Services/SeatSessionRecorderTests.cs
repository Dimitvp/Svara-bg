using Microsoft.Extensions.Logging;

namespace Svara.Game.Tests.Application.Services;

/// <summary>B6 metrics: how long people sit, how many hands they play, and who was there when they sat.</summary>
public sealed class SeatSessionRecorderTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Keeps each log call's structured properties.</summary>
    private sealed class CapturingLogger : ILogger<SeatSessionRecorder>
    {
        public List<IReadOnlyDictionary<string, object?>> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
                Entries.Add(properties.ToDictionary(p => p.Key, p => p.Value));
        }
    }

    [Theory]
    [InlineData(0, 0, "alone")]
    [InlineData(3, 0, "bots")]
    [InlineData(0, 2, "people")]
    [InlineData(2, 1, "mixed")]
    public void Company_Kinds(int bots, int people, string kind)
        => new TableCompany(bots, people).Kind.Should().Be(kind);

    [Fact]
    public void A_Seat_Remembers_Who_Was_There_When_It_Joined()
    {
        var table = new Table(TableRules.Default, _showdown, PlayerId.New(), isHouseTable: true, name: "Стандарт");
        table.Join(PlayerId.New(), 200m, "Pesho", isBot: true);
        table.Join(PlayerId.New(), 200m, "Gosho", isBot: true);
        table.Join(PlayerId.New(), 200m, "ivan");

        var maria = table.Join(PlayerId.New(), 200m, "maria");

        maria.CompanyAtJoin.Should().Be(new TableCompany(Bots: 2, People: 1));
    }

    [Fact]
    public void A_Seat_Counts_The_Hands_It_Was_Dealt_Into()
    {
        var table = new Table(TableRules.Default, _showdown, PlayerId.New());
        var a = table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        a.HandsPlayed.Should().Be(0);

        var round = table.StartRound();
        round.CollectAntes(table.Seats, 10m);
        round.DealCards(table.Seats);
        a.HandsPlayed.Should().Be(1);

        a.ReceiveHand(Deck.Shuffled().DealHand()); // e.g. a Svarka continuation deals again
        a.HandsPlayed.Should().Be(2);
    }

    [Fact]
    public void Records_A_Persons_Session_With_Its_Length_Hands_And_Company()
    {
        var time   = new FixedTime(new DateTimeOffset(2026, 9, 26, 20, 0, 0, TimeSpan.Zero));
        var logger = new CapturingLogger();
        var table  = new Table(TableRules.Default, _showdown, PlayerId.New(), isHouseTable: true, name: "Стандарт");
        table.Join(PlayerId.New(), 200m, "Pesho", isBot: true);
        var person = table.Join(PlayerId.New(), 200m, "ivan");
        time.Now = person.JoinedAt.AddMinutes(7);

        new SeatSessionRecorder(time, logger).SeatEnded(table, person, SeatEndReason.Left);

        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry["Seconds"].Should().Be(420);
        entry["Company"].Should().Be("bots");
        entry["EndedBy"].Should().Be("left");
        entry["TableName"].Should().Be("Стандарт");
        entry["IsHouseTable"].Should().Be(true);
    }

    [Fact]
    public void Bots_Are_Not_Recorded()
    {
        var logger = new CapturingLogger();
        var table  = new Table(TableRules.Default, _showdown, PlayerId.New());
        var bot    = table.Join(PlayerId.New(), 200m, "Pesho", isBot: true);

        new SeatSessionRecorder(TimeProvider.System, logger).SeatEnded(table, bot, SeatEndReason.Left);

        logger.Entries.Should().BeEmpty();
    }
}

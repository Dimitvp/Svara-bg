namespace Svara.Stats.Tests.Api;

/// <summary>Small builder for Stats test data: players and the rounds they played.</summary>
public sealed class StatsSeed
{
    private readonly StatsDbContext _db;

    public StatsSeed(StatsDbContext db) => _db = db;

    public PlayerStats Player(string name, decimal netChips = 0m, int rounds = 0, int wins = 0)
    {
        var player = new PlayerStats
        {
            PlayerId    = Guid.NewGuid(),
            DisplayName = name,
            NetChips    = netChips,
            TotalRounds = rounds,
            TotalWins   = wins,
            CreatedAt   = StatsApiFactory.Now.AddDays(-30),
        };
        _db.PlayerStats.Add(player);
        return player;
    }

    public RoundRecord Round(
        DateTimeOffset occurredAt,
        ThreeSevensVariant variant = ThreeSevensVariant.SevensBeat,
        bool twoSevens = true,
        bool svarka    = false)
    {
        var round = new RoundRecord
        {
            RoundId            = Guid.NewGuid(),
            TableId            = Guid.NewGuid(),
            OccurredAt         = occurredAt,
            PotSize            = 20m,
            WasSvarka          = svarka,
            ThreeSevensVariant = variant,
            TwoSevensEnabled   = twoSevens,
        };
        _db.RoundRecords.Add(round);
        return round;
    }

    public void Played(PlayerStats player, RoundRecord round, decimal net, bool folded = false)
    {
        var chipsIn = 10m;
        _db.RoundParticipants.Add(new RoundParticipant
        {
            RoundId  = round.RoundId,
            PlayerId = player.PlayerId,
            ChipsIn  = chipsIn,
            ChipsOut = chipsIn + net,
            NetChips = net,
            Folded   = folded,
            Round    = round,
            Player   = player,
        });
    }
}

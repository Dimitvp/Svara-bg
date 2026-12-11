namespace Svara.Game.Tests.Domain;

public sealed class PotTests
{
    private static readonly PlayerId Player = PlayerId.New();
    private static readonly PlayerId Other  = PlayerId.New();

    [Fact]
    public void Tracks_What_Each_Player_Put_In()
    {
        var pot = Pot.Empty().Add(Player, 10m).Add(Other, 20m).Add(Player, 5m);

        pot.Total.Should().Be(35m);
        pot.ContributionOf(Player).Should().Be(15m);
        pot.ContributionOf(Other).Should().Be(20m);
        pot.ContributionOf(PlayerId.New()).Should().Be(0m);
    }

    [Fact]
    public void Subtract_Takes_From_That_Players_Contribution()
    {
        var pot = Pot.Empty().Add(Player, 10m).Add(Other, 20m).Subtract(Other, 20m);

        pot.Total.Should().Be(10m);
        pot.ContributionOf(Other).Should().Be(0m);
    }

    [Fact]
    public void Subtract_Cannot_Take_More_Than_The_Player_Put_In()
    {
        var act = () => Pot.Empty().Add(Player, 10m).Subtract(Other, 5m);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Empty_Starts_At_Zero()
    {
        Pot.Empty().Total.Should().Be(0m);
    }

    [Fact]
    public void Add_Increases_Total()
    {
        var pot = Pot.Empty().Add(Player, 10m).Add(Player, 5m);

        pot.Total.Should().Be(15m);
    }

    [Fact]
    public void Add_Is_Immutable()
    {
        var original = Pot.Empty();
        var updated  = original.Add(Player, 10m);

        original.Total.Should().Be(0m);
        updated.Total.Should().Be(10m);
    }

    [Fact]
    public void Add_Throws_For_Zero_Amount()
    {
        var act = () => Pot.Empty().Add(Player, 0m);

        act.Should().Throw<ArgumentException>().WithParameterName("amount");
    }

    [Fact]
    public void Add_Throws_For_Negative_Amount()
    {
        var act = () => Pot.Empty().Add(Player, -5m);

        act.Should().Throw<ArgumentException>().WithParameterName("amount");
    }

    [Fact]
    public void SvarkaCost_Splits_Evenly()
    {
        var pot = Pot.Empty().Add(Player, 90m);

        pot.SvarkaCost(3).Should().Be(30m);
    }

    [Fact]
    public void SvarkaCost_Handles_Decimal_Split()
    {
        var pot = Pot.Empty().Add(Player, 100m);

        // 100 / 3 = 33.333... floors to 33.33 (2 dp, rounded down)
        pot.SvarkaCost(3).Should().Be(33.33m);
    }

    [Fact]
    public void SvarkaCost_Rounds_Down_Not_To_Nearest()
    {
        // 1 / 8 = 0.125 — AwayFromZero would round this up to 0.13; the entry
        // fee must always round DOWN in the joining player's favor.
        var pot = Pot.Empty().Add(Player, 1m);

        pot.SvarkaCost(8).Should().Be(0.12m);
    }

    [Fact]
    public void SvarkaCost_Throws_For_Zero_Count()
    {
        var act = () => Pot.Empty().Add(Player, 100m).SvarkaCost(0);

        act.Should().Throw<ArgumentException>().WithParameterName("tiedPlayerCount");
    }
}

using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Tests.Domain;

public sealed class BotTableSettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_New_Table_Allows_All_Its_Bots()
        => BotTableSetting.FirstSeen("Стандарт", capacity: 3).MaxBots.Should().Be(3);

    [Fact]
    public void A_Report_Updates_Who_Sits_There()
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);

        table.Report(capacity: 3, humansSeated: 1, botsSeated: 2, Now);

        table.HumansSeated.Should().Be(1);
        table.BotsSeated.Should().Be(2);
        table.LastReportAt.Should().Be(Now);
    }

    [Fact]
    public void A_Smaller_Capacity_Lowers_The_Limit_With_It()
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);

        table.Report(capacity: 2, 0, 0, Now);

        table.MaxBots.Should().Be(2);
    }

    [Fact]
    public void A_Larger_Capacity_Allows_The_New_Bots_Where_All_Were_Allowed()
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);

        table.Report(capacity: 5, 0, 0, Now);

        table.MaxBots.Should().Be(5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_Larger_Capacity_Keeps_A_Limit_An_Admin_Lowered(int limit)
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);
        table.SetLimit(limit, Guid.NewGuid(), Now);

        table.Report(capacity: 5, 0, 0, Now);

        table.MaxBots.Should().Be(limit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void An_Admin_Sets_A_Limit_Within_The_Capacity(int maxBots)
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);
        var admin = Guid.NewGuid();

        table.SetLimit(maxBots, admin, Now);

        table.MaxBots.Should().Be(maxBots);
        table.LimitChangedBy.Should().Be(admin);
        table.LimitChangedAt.Should().Be(Now);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void A_Limit_Outside_The_Capacity_Is_Refused(int maxBots)
    {
        var table = BotTableSetting.FirstSeen("Стандарт", 3);

        var act = () => table.SetLimit(maxBots, Guid.NewGuid(), Now);

        act.Should().Throw<InvalidBotLimitException>().WithMessage("*между 0 и 3*");
        table.MaxBots.Should().Be(3);
    }
}

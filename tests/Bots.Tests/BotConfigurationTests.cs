using System.ComponentModel.DataAnnotations;
using Svara.Bots.Game;

namespace Svara.Bots.Tests;

public sealed class BotConfigurationTests
{
    private static List<ValidationResult> Validate(BotOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void Disabled_Bots_Need_No_Configuration()
        => Validate(new BotOptions { Enabled = false }).Should().BeEmpty();

    [Fact]
    public void Enabled_Bots_Need_Every_Url_Secret_And_A_Table()
    {
        var errors = Validate(new BotOptions { Enabled = true });

        errors.SelectMany(e => e.MemberNames).Should().BeEquivalentTo(
            [nameof(BotOptions.IdentityUrl), nameof(BotOptions.GameUrl), nameof(BotOptions.ClientSecret),
             nameof(BotOptions.Password), nameof(BotOptions.IdentityInternalKey), nameof(BotOptions.Tables)]);
    }

    [Fact]
    public void Every_Table_Needs_A_Name_And_Accounts()
    {
        var options = TestSupport.Options(o => o.Tables.Add(new BotTableOptions { Name = "Стандарт" })).Value;

        Validate(options).Should().ContainSingle(e => e.ErrorMessage!.Contains("Name and at least one account"));
    }

    [Fact]
    public void A_Bot_Plays_At_One_Table_Only()
    {
        var options = TestSupport.Options(o =>
            o.Tables.Add(new BotTableOptions { Name = "Стандарт", Accounts = ["pesho"] })).Value;

        Validate(options).Should().ContainSingle(e => e.ErrorMessage!.Contains("one table only"));
    }

    [Fact]
    public void A_Complete_Configuration_Is_Valid()
        => Validate(TestSupport.Options().Value).Should().BeEmpty();

    [Fact]
    public void The_Table_Is_The_House_Table_With_That_Exact_Name()
    {
        TableSummary Table(string name, bool house) => new(Guid.NewGuid().ToString(), name, house, 10m, 0, 9, "Waiting");
        var playersCopy = Table("Класика — 777 Цар", house: false);
        var house       = Table("Класика — 777 Цар", house: true);

        GameLobbyClient.PickHouseTable([playersCopy, Table("Стандарт", true), house], "Класика — 777 Цар")
            .Should().BeSameAs(house);
        GameLobbyClient.PickHouseTable([playersCopy], "Класика — 777 Цар").Should().BeNull();
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 60)]
    [InlineData(9, 60)]
    public void Retries_Back_Off_Up_To_A_Minute(int failures, int seconds)
    {
        BotSession.RetryDelay(failures, jitter: 0).Should().Be(TimeSpan.FromSeconds(seconds));
        BotSession.RetryDelay(failures, jitter: 1).Should().Be(TimeSpan.FromSeconds(seconds * 1.25));
    }
}

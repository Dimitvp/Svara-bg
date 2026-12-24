using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Svara.Bots.Game;
using Svara.Shared.Domain.Enums;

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
    public void Rules_Game_Would_Refuse_Are_Caught_At_Startup()
    {
        var options = TestSupport.Options(o => o.Tables.Add(new BotTableOptions
        {
            Name     = "Кварталната",
            Accounts = ["BaiPetko"],
            Create   = new CreatedTableOptions { ThreeSevensVariant = ThreeSevensVariant.Standard, TwoSevensEnabled = true },
        })).Value;

        Validate(options).Should().ContainSingle(e => e.ErrorMessage!.Contains("'Кварталната' can't be created"));
    }

    // ── the shipped configuration ────────────────────────────────────────────

    private static BotOptions ShippedOptions()
    {
        var options = TestSupport.Options(o => o.Tables.Clear()).Value;
        SettingsOf("Bots").GetSection(BotOptions.SectionName).Bind(options);
        options.Enabled = true;
        return options;
    }

    private static string ServiceDirectory(string service)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Svara.slnx"))) root = root.Parent!;
        return Path.Combine(root.FullName, "src", "Services", service);
    }

    private static IConfiguration SettingsOf(string service) => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(ServiceDirectory(service), "appsettings.json")).Build();

    [Fact]
    public void The_Shipped_Configuration_Is_Valid_With_Five_Bots_At_Every_Table()
    {
        var options = ShippedOptions();

        Validate(options).Should().BeEmpty();
        options.Tables.Should().OnlyContain(t => t.Accounts.Count == 5);
        options.Tables.Count(t => t.Create is not null).Should().Be(3);
    }

    [Fact]
    public void Identity_Seeds_Every_Bot_That_Plays()
        => SettingsOf("Identity").GetSection("Bots:Accounts").Get<string[]>()
            .Should().BeEquivalentTo(ShippedOptions().AllAccounts);

    [Fact]
    public void Every_Bot_Has_An_Avatar_Of_Its_Own_That_Exists()
    {
        var avatars  = SettingsOf("Identity").GetSection("Bots:Avatars").Get<Dictionary<string, string>>()!;
        var existing = Directory.EnumerateFiles(Path.Combine(ServiceDirectory("Identity"), "wwwroot", "avatars-defaults"))
            .Select(Path.GetFileName);

        avatars.Keys.Should().BeEquivalentTo(ShippedOptions().AllAccounts);
        avatars.Values.Should().OnlyHaveUniqueItems().And.BeSubsetOf(existing);
    }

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

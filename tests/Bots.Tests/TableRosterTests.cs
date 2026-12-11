using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Svara.Bots.Auth;
using Svara.Bots.Game;

namespace Svara.Bots.Tests;

/// <summary>
/// The user's rule (2026-09-26): 3 bots at a table nobody sits at; one leaves when a person sits
/// down; all leave once there are two people — and they come back as people leave.
/// </summary>
public sealed class TableRosterTests
{
    private static TableRoster Roster() => new("Класика — 777 Цар", ["Pesho", "Gosho", "Tosho"]);

    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    [InlineData(5, 0)]
    public void Bots_Make_Room_For_People(int humans, int bots)
        => TableRoster.DesiredBots(humans, capacity: 3).Should().Be(bots);

    [Fact]
    public void Nobody_Sits_Before_The_Table_Was_Looked_At()
        => Roster().IsWanted("Pesho").Should().BeFalse();

    [Fact]
    public void The_Last_Listed_Bot_Is_The_First_To_Leave()
    {
        var roster = Roster();

        roster.SetHumans(0);
        roster.Accounts.Should().OnlyContain(a => roster.IsWanted(a));

        roster.SetHumans(1);
        roster.IsWanted("Pesho").Should().BeTrue();
        roster.IsWanted("Gosho").Should().BeTrue();
        roster.IsWanted("Tosho").Should().BeFalse();

        roster.SetHumans(2);
        roster.Accounts.Should().OnlyContain(a => !roster.IsWanted(a));
    }

    [Fact]
    public async Task A_Waiting_Bot_Sits_Down_Once_It_Is_Wanted_Again()
    {
        var roster = Roster();
        roster.SetHumans(2);
        var changes = 0;
        roster.Changed += () => changes++;

        var waiting = roster.WaitUntilWantedAsync("Tosho", default);
        roster.SetHumans(1);
        await Task.Delay(50);
        waiting.IsCompleted.Should().BeFalse("with one person only two bots sit");

        roster.SetHumans(0);
        await waiting.WaitAsync(TimeSpan.FromSeconds(1));
        changes.Should().Be(2);
    }

    [Fact]
    public void The_Coordinator_Counts_People_Not_Bots()
    {
        var classic  = Roster();
        var standard = new TableRoster("Стандарт", ["Stamat", "Ginka", "Penka"]);
        var coordinator = new RosterCoordinator(
            [classic, standard], null!, null!, null!, TestSupport.Options(), new FakeTimeProvider(),
            NullLogger<RosterCoordinator>.Instance);

        coordinator.Apply(
        [
            new TableSummary("1", "Класика — 777 Цар", true, 10m, SeatsOccupied: 4, SeatsTotal: 9, "NormalBet", BotsSeated: 3),
            new TableSummary("2", "Стандарт",          true, 10m, SeatsOccupied: 3, SeatsTotal: 9, "Waiting",   BotsSeated: 3),
            new TableSummary("3", "Класика — 777 Цар", false, 10m, SeatsOccupied: 0, SeatsTotal: 9, "Waiting"), // a player's table
        ]);

        classic.Desired.Should().Be(2, "one person sits among the three bots");
        standard.Desired.Should().Be(3, "only bots sit there");
    }

    [Fact]
    public void A_Table_Game_Has_Not_Created_Yet_Changes_Nothing()
    {
        var roster = Roster();
        var coordinator = new RosterCoordinator(
            [roster], null!, null!, null!, TestSupport.Options(), new FakeTimeProvider(), NullLogger<RosterCoordinator>.Instance);

        coordinator.Apply([]);

        roster.Desired.Should().Be(0);
    }

    // ── admin panel limits ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(3, 0, 3)]
    [InlineData(2, 0, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(0, 0, 0)]
    [InlineData(3, 2, 0)]
    public void The_Admin_Limit_Caps_How_Many_Bots_Sit(int limit, int humans, int bots)
    {
        var roster = Roster();

        roster.SetLimit(limit);
        roster.SetHumans(humans);

        roster.Desired.Should().Be(bots);
    }

    [Fact]
    public void Turning_A_Table_Off_Sends_Its_Seated_Bots_Away_And_On_Brings_Them_Back()
    {
        var roster = Roster();
        roster.SetHumans(0);
        var changes = 0;
        roster.Changed += () => changes++;

        roster.SetLimit(0);
        roster.Accounts.Should().OnlyContain(a => !roster.IsWanted(a));

        roster.SetLimit(3);
        roster.Accounts.Should().OnlyContain(a => roster.IsWanted(a));
        changes.Should().Be(2);
    }

    [Fact]
    public void A_Limit_Above_The_Bots_A_Table_Has_Is_Clamped()
    {
        var roster = Roster();

        roster.SetLimit(9);

        roster.Limit.Should().Be(3);
    }

    [Fact]
    public void The_Coordinator_Reports_Every_Table_And_Applies_The_Admin_Limits()
    {
        var classic  = Roster();
        var standard = new TableRoster("Стандарт", ["Stamat", "Ginka", "Penka"]);
        var coordinator = new RosterCoordinator(
            [classic, standard], null!, null!, null!, TestSupport.Options(), new FakeTimeProvider(),
            NullLogger<RosterCoordinator>.Instance);

        var reports = coordinator.Reports(
        [
            new TableSummary("1", "Класика — 777 Цар", true, 10m, SeatsOccupied: 3, SeatsTotal: 9, "NormalBet", BotsSeated: 2),
        ]);
        coordinator.ApplyLimits([new Svara.Bots.Admin.BotTableLimit("Стандарт", 0), new Svara.Bots.Admin.BotTableLimit("Unknown", 1)]);

        reports.Should().BeEquivalentTo(new[]
        {
            new Svara.Bots.Admin.BotTableReport("Класика — 777 Цар", 3, HumansSeated: 1, BotsSeated: 2),
            new Svara.Bots.Admin.BotTableReport("Стандарт", 3, HumansSeated: 0, BotsSeated: 0), // not created yet
        });
        standard.Limit.Should().Be(0);
        classic.Limit.Should().Be(3);
    }
}

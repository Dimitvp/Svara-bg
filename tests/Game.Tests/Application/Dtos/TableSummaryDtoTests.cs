namespace Svara.Game.Tests.Application.Dtos;

public sealed class TableSummaryDtoTests
{
    [Fact]
    public void Counts_The_House_Bots_Among_The_Seated()
    {
        var table = new Table(TableRules.Default, new ShowdownService(new HandScorer()), PlayerId.New());
        table.Join(PlayerId.New(), 500m, "ivan");
        table.Join(PlayerId.New(), 500m, "Pesho", isBot: true);
        table.Join(PlayerId.New(), 500m, "Gosho", isBot: true);

        var dto = TableSummaryDto.From(table);

        dto.SeatsOccupied.Should().Be(3);
        dto.BotsSeated.Should().Be(2);
    }

    [Fact]
    public void Lists_The_Seated_With_Their_Current_Chips_And_Avatar()
    {
        var ivan  = PlayerId.New();
        var table = new Table(TableRules.Default, new ShowdownService(new HandScorer()), PlayerId.New());
        table.Join(ivan, 500m, "ivan", "/avatars/ivan.png", avatarOffsetX: -10, avatarOffsetY: 5, avatarZoom: 120);
        table.Join(PlayerId.New(), 300m, "Pesho", isBot: true);
        table.FindSeat(ivan)!.PlaceBet(50m);

        var players = TableSummaryDto.From(table).Players;

        players.Should().HaveCount(2);
        players[0].Should().Be(new TableSummaryPlayerDto(
            ivan.Value.ToString(), "ivan", IsBot: false, Chips: 450m, "/avatars/ivan.png", -10, 5, 120));
        players[1].Should().Match<TableSummaryPlayerDto>(p =>
            p.DisplayName == "Pesho" && p.IsBot && p.Chips == 300m && p.AvatarUrl == null);
    }

    [Fact]
    public void Lists_Nobody_At_An_Empty_Table()
    {
        var table = new Table(TableRules.Default, new ShowdownService(new HandScorer()), PlayerId.New());

        TableSummaryDto.From(table).Players.Should().BeEmpty();
    }
}

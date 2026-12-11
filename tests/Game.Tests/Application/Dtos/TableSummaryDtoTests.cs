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
}

namespace Svara.Game.Tests.Application.Dtos;

public sealed class TableStateDtoTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());

    [Fact]
    public void From_Has_No_Actor_Options_Without_A_Round()
    {
        var table = new Table(TableRules.Default, _showdown, PlayerId.New());
        table.Join(PlayerId.New(), 500m);

        var dto = TableStateDto.From(table);

        dto.CurrentActorId.Should().BeNull();
        dto.CurrentActorOptions.Should().BeNull();
    }

    [Fact]
    public void From_Carries_The_Current_Actors_Legal_Actions()
    {
        var table = new Table(TableRules.Default, _showdown, PlayerId.New());
        table.Join(PlayerId.New(), 500m);
        table.Join(PlayerId.New(), 500m);
        var round = table.StartRound();
        var seats = table.Seats.ToList();
        round.CollectAntes(seats, TableRules.Default.AnteAmount);
        round.DealCards(seats);
        var actor = round.CurrentActorId!.Value;

        var dto = TableStateDto.From(table);

        dto.CurrentActorId.Should().Be(actor.Value.ToString());
        dto.CurrentActorOptions.Should().Be(LegalActionsDto.From(round.GetLegalActions(actor)));
        dto.CurrentActorOptions!.CanBlind.Should().BeTrue();
    }
}

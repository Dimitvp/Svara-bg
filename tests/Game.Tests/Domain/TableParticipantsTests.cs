namespace Svara.Game.Tests.Domain;

/// <summary>F2e: who may read and write a table's chat (Table.ParticipantIds).</summary>
public sealed class TableParticipantsTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());
    private readonly PlayerId _admin = PlayerId.New();

    private Table PublicTable()  => new(TableRules.Default, _showdown, _admin);
    private Table PrivateTable() => new(TableRules.Default, _showdown, _admin, password: "tajna");

    [Fact]
    public void Seated_Player_Is_A_Participant()
    {
        var table  = PrivateTable();
        var player = PlayerId.New();
        table.Join(player, 100m);

        table.ParticipantIds().Should().Contain(player);
    }

    [Fact]
    public void Seated_Player_In_The_Disconnect_Grace_Period_Stays_A_Participant()
    {
        var table  = PublicTable();
        var player = PlayerId.New();
        table.Join(player, 100m).ReceiveHand(
        [
            Card.Of(Suit.Hearts, Rank.Ace), Card.Of(Suit.Spades, Rank.King), Card.Of(Suit.Clubs, Rank.Nine),
        ]);
        table.MarkDisconnected(player);

        table.Seats.Single().Status.Should().Be(SeatStatus.Disconnected);
        table.ParticipantIds().Should().Contain(player);
    }

    [Fact]
    public void Approved_Observer_Is_A_Participant()
    {
        var table    = PrivateTable();
        var observer = PlayerId.New();
        table.AddObserver(observer, "Кибик", null);
        table.ApproveObserver(_admin, observer);

        table.ParticipantIds().Should().Contain(observer);
    }

    [Fact]
    public void Observer_On_A_Public_Table_Is_Approved_At_Once_And_Is_A_Participant()
    {
        var table    = PublicTable();
        var observer = PlayerId.New();
        table.AddObserver(observer, "Кибик", null);

        table.ParticipantIds().Should().Contain(observer);
    }

    [Fact]
    public void Pending_Observer_Is_Not_A_Participant()
    {
        var table    = PrivateTable();
        var observer = PlayerId.New();
        table.AddObserver(observer, "Кибик", null);

        table.ParticipantIds().Should().NotContain(observer);
    }

    [Fact]
    public void Stranger_Is_Not_A_Participant_Of_A_Private_Table()
    {
        var table = PrivateTable();
        table.Join(PlayerId.New(), 100m);

        table.ParticipantIds().Should().NotContain(PlayerId.New());
    }

    [Fact]
    public void Player_Who_Left_Is_No_Longer_A_Participant()
    {
        var table  = PublicTable();
        var player = PlayerId.New();
        table.Join(player, 100m);
        table.Leave(player);

        table.ParticipantIds().Should().NotContain(player);
    }

    [Fact]
    public void Kicked_Player_Is_No_Longer_A_Participant()
    {
        var table  = PrivateTable();
        var player = PlayerId.New();
        table.Join(_admin, 100m);
        table.Join(player, 100m);
        table.Kick(_admin, player);

        table.ParticipantIds().Should().NotContain(player);
    }
}

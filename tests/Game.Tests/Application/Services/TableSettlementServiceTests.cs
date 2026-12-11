using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Svara.Game.Hubs;
using Svara.Game.Infrastructure;

namespace Svara.Game.Tests.Application.Services;

/// <summary>S1: table chips always find their way back to Identity — on leave, shutdown and after a crash.</summary>
public sealed class TableSettlementServiceTests
{
    private readonly IShowdownService        _showdown = new ShowdownService(new HandScorer());
    private readonly TableManager            _tables;
    private readonly SpyChipsService         _chips    = new();
    private readonly InMemorySeatEscrowStore _escrow   = new();
    private readonly SpySessionService       _sessions = new();
    private readonly IHubContext<GameHub>    _hub      = Substitute.For<IHubContext<GameHub>>();
    private readonly TableSettlementService  _settlement;

    public TableSettlementServiceTests()
    {
        _tables     = new TableManager(_showdown);
        _settlement = new TableSettlementService(_tables, _chips, _escrow, _sessions, _hub,
            NullLogger<TableSettlementService>.Instance);
    }

    private (Table Table, PlayerId P1, PlayerId P2) TableWithHandInProgress()
    {
        var table = _tables.CreateTable(TableRules.Default, PlayerId.New(), "Админ", "маса");
        var p1 = PlayerId.New();
        var p2 = PlayerId.New();
        table.Join(p1, 200m);
        table.Join(p2, 100m);
        var seats = table.Seats.ToList();
        var round = table.StartRound();
        round.CollectAntes(seats, 10m);
        round.DealCards(seats);
        round.EndBlindBetting(round.CurrentActorId!.Value);
        round.PlaceBet(seats.First(s => s.PlayerId == round.CurrentActorId), BetAction.Raise, 30m);
        return (table, p1, p2);
    }

    private async Task<decimal?> EscrowOf(PlayerId playerId) =>
        (await _escrow.GetAllAsync()).SingleOrDefault(e => e.PlayerId == playerId)?.Amount;

    [Fact]
    public async Task RecordStacks_Writes_Each_Seats_Stack_At_Hand_Start()
    {
        var (table, p1, p2) = TableWithHandInProgress();

        await _settlement.RecordStacksAsync(table);

        (await EscrowOf(p1)).Should().Be(200m);
        (await EscrowOf(p2)).Should().Be(100m);
    }

    [Fact]
    public async Task PayOut_Credits_Identity_Then_Drops_The_Escrow()
    {
        var (table, p1, _) = TableWithHandInProgress();
        await _settlement.RecordStacksAsync(table);

        var paid = await _settlement.PayOutAsync(p1, table.Id, 150m);

        paid.Should().BeTrue();
        _chips.Calls.Should().ContainSingle(c => c.PlayerId == p1 && c.Delta == 150m);
        (await EscrowOf(p1)).Should().BeNull();
    }

    [Fact]
    public async Task Failed_PayOut_Keeps_What_Is_Owed_In_The_Escrow()
    {
        var (table, p1, _) = TableWithHandInProgress();
        await _settlement.RecordStacksAsync(table);
        _chips.FailCredits = true;

        var paid = await _settlement.PayOutAsync(p1, table.Id, 150m);

        paid.Should().BeFalse();
        (await EscrowOf(p1)).Should().Be(150m, "what the leaving player is owed now — not their hand-start stack");
    }

    [Fact]
    public async Task Shutdown_Voids_The_Hand_Pays_Every_Seat_And_Releases_Their_Locks()
    {
        var (table, p1, p2) = TableWithHandInProgress();
        await _settlement.RecordStacksAsync(table);

        await _settlement.SettleAllTablesAsync(CancellationToken.None);

        _chips.Calls.Should().BeEquivalentTo(new[] { (p1, 200m), (p2, 100m) });
        _sessions.LeaveCalls.Should().BeEquivalentTo(new[] { p1, p2 });
        (await _escrow.GetAllAsync()).Should().BeEmpty();
        _tables.GetAllTables().Should().BeEmpty("no seat may be paid twice by a later leave");
    }

    [Fact]
    public async Task Shutdown_Payout_That_Fails_Stays_In_The_Escrow_For_The_Next_Start()
    {
        var (table, p1, p2) = TableWithHandInProgress();
        await _settlement.RecordStacksAsync(table);
        _chips.FailCredits = true;

        await _settlement.SettleAllTablesAsync(CancellationToken.None);

        (await EscrowOf(p1)).Should().Be(200m);
        (await EscrowOf(p2)).Should().Be(100m);
    }

    [Fact]
    public async Task Orphaned_Escrow_Is_Paid_Out_Once_And_A_Rerun_Pays_Nothing()
    {
        var crashedTable = TableId.New();
        var p1 = PlayerId.New();
        var p2 = PlayerId.New();
        await _escrow.RecordAsync(p1, crashedTable, 180m);
        await _escrow.RecordAsync(p2, crashedTable, 120m);

        (await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None)).Should().Be(0);
        (await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None)).Should().Be(0);

        _chips.Calls.Should().BeEquivalentTo(new[] { (p1, 180m), (p2, 120m) }, "each seat is paid exactly once");
        (await _escrow.GetAllAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Escrow_Of_A_Live_Table_Is_Not_Orphaned()
    {
        var (table, p1, _) = TableWithHandInProgress();
        await _settlement.RecordStacksAsync(table);

        await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None);

        _chips.Calls.Should().BeEmpty();
        (await EscrowOf(p1)).Should().Be(200m);
    }

    [Fact]
    public async Task Orphaned_Escrow_That_Cannot_Be_Paid_Yet_Is_Counted_And_Kept()
    {
        var p1 = PlayerId.New();
        await _escrow.RecordAsync(p1, TableId.New(), 90m);
        _chips.FailCredits = true;

        (await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None)).Should().Be(1);

        (await EscrowOf(p1)).Should().Be(90m);
    }

    [Fact]
    public async Task Escrow_Of_A_Player_Identity_No_Longer_Knows_Is_Dropped_Not_Retried_Forever()
    {
        var gone = PlayerId.New();
        await _escrow.RecordAsync(gone, TableId.New(), 90m);
        _chips.MissingPlayers.Add(gone);

        (await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None)).Should().Be(0, "nothing is left to retry");
        (await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None)).Should().Be(0);

        _chips.CreditAttempts.Should().Be(1, "the second pass finds no entry to try again");
        (await _escrow.GetAllAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_Pays_Out_What_A_Crash_Left_And_Clears_Every_Table_Lock()
    {
        var p1 = PlayerId.New();
        await _escrow.RecordAsync(p1, TableId.New(), 75m);
        var lifecycle = new TableSettlementLifecycleService(_settlement, _sessions,
            Substitute.For<Microsoft.Extensions.Hosting.IHostApplicationLifetime>(), NullLogger<TableSettlementLifecycleService>.Instance);

        await lifecycle.StartingAsync(CancellationToken.None);
        await lifecycle.StartingAsync(CancellationToken.None); // a second start finds nothing left

        _chips.Calls.Should().ContainSingle(c => c.PlayerId == p1 && c.Delta == 75m);
        _sessions.ReleaseAllCalls.Should().Be(2);
        (await _escrow.GetAllAsync()).Should().BeEmpty();
    }
}

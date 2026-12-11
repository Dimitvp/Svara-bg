using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Svara.Game.Hubs;
using Svara.Game.Infrastructure;

namespace Svara.Game.Tests.Application.Services;

/// <summary>
/// F1b: BuyInService owns the lock → debit → Table.Join → (on failure) refund + release-lock
/// sequence for every buy-in call site. Unit-level — real Table domain object, fake session lock
/// and fake chips service, no HTTP/SignalR involved.
/// </summary>
public sealed class BuyInServiceTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());
    private readonly SpyChipsService  _chips    = new();
    private readonly SpySessionService _sessions = new();
    private readonly InMemorySeatEscrowStore _escrow = new();

    private readonly TableSettlementService _settlement;

    public BuyInServiceTests() =>
        _settlement = new TableSettlementService(new TableManager(_showdown), _chips, _escrow, _sessions,
            Substitute.For<IHubContext<GameHub>>(), NullLogger<TableSettlementService>.Instance);

    private BuyInService CreateService() => new(_sessions, _chips, _escrow, _settlement);

    /// <summary>
    /// The escrow is written before the debit, so every failed buy-in must leave none behind: a Game
    /// restart would otherwise "refund" chips that were never taken. Runs the startup recovery to
    /// prove it — it must credit nothing.
    /// </summary>
    private async Task ExpectNoEscrowLeftForStartupToRefund()
    {
        (await _escrow.GetAllAsync()).Should().BeEmpty();
        var creditsBefore = _chips.Calls.Count;
        await _settlement.PayOutOrphanedEscrowAsync(CancellationToken.None);
        _chips.Calls.Should().HaveCount(creditsBefore, "startup recovery must not pay back a buy-in again");
    }

    private Table NewTable() => new(TableRules.Default, _showdown, PlayerId.New());

    [Fact]
    public async Task Success_Seats_The_Player_And_Issues_No_Refund()
    {
        var table    = NewTable();
        var playerId = PlayerId.New();

        var result = await CreateService().BuyInAsync(
            table, playerId, 100m, "Играч", null, null, null, null, isBot: false, "join-table");

        result.Success.Should().BeTrue();
        table.Seats.Should().ContainSingle(s => s.PlayerId == playerId && s.Chips == 100m);
        _chips.DebitCalls.Should().ContainSingle(c => c.PlayerId == playerId && c.Amount == 100m);
        _chips.Calls.Should().BeEmpty("a successful buy-in must never issue a refund/credit");
        _sessions.LeaveCalls.Should().BeEmpty("the session lock must stay held for a seated player");
        (await _escrow.GetAllAsync()).Should().ContainSingle(e => e.PlayerId == playerId && e.Amount == 100m,
            "a seated player's buy-in is crash-safe from the start");
    }

    [Fact]
    public async Task InsufficientBalance_Does_Not_Seat_Releases_Lock_And_Refunds_Nothing()
    {
        var table    = NewTable();
        var playerId = PlayerId.New();
        _chips.SetDebitResult(playerId, ChipDebitResult.InsufficientBalance);

        var result = await CreateService().BuyInAsync(
            table, playerId, 100m, "Играч", null, null, null, null, isBot: false, "join-table");

        result.Outcome.Should().Be(BuyInOutcome.InsufficientBalance);
        table.Seats.Should().BeEmpty();
        _sessions.LeaveCalls.Should().ContainSingle(p => p == playerId);
        _chips.Calls.Should().BeEmpty("nothing was ever debited, so nothing should be refunded");
        await ExpectNoEscrowLeftForStartupToRefund();
    }

    [Fact]
    public async Task Unavailable_Does_Not_Seat_And_Releases_Lock()
    {
        var table    = NewTable();
        var playerId = PlayerId.New();
        _chips.SetDebitResult(playerId, ChipDebitResult.Unavailable);

        var result = await CreateService().BuyInAsync(
            table, playerId, 100m, "Играч", null, null, null, null, isBot: false, "join-table");

        result.Outcome.Should().Be(BuyInOutcome.ChipsServiceUnavailable);
        table.Seats.Should().BeEmpty();
        _sessions.LeaveCalls.Should().ContainSingle(p => p == playerId);
        _chips.Calls.Should().BeEmpty();
        await ExpectNoEscrowLeftForStartupToRefund();
    }

    [Fact]
    public async Task TableJoinThrowsAfterSuccessfulDebit_RefundsExactlyOnce_AndReleasesLock()
    {
        var table    = NewTable();
        var playerId = PlayerId.New();
        // Pre-seat the player directly (bypassing BuyInService) so the domain's own
        // "already seated" guard makes Table.Join throw on the BuyInService attempt below,
        // after the debit has already gone through.
        table.Join(playerId, 100m);
        _chips.Clear();

        var result = await CreateService().BuyInAsync(
            table, playerId, 250m, "Играч", null, null, null, null, isBot: false, "join-table");

        result.Outcome.Should().Be(BuyInOutcome.DomainRejected);
        result.DomainErrorMessage.Should().NotBeNullOrEmpty();
        table.Seats.Should().ContainSingle(); // still just the original pre-seated entry
        _chips.DebitCalls.Should().ContainSingle(c => c.PlayerId == playerId && c.Amount == 250m);
        _chips.Calls.Should().ContainSingle(c => c.PlayerId == playerId && c.Delta == 250m,
            "the failed buy-in's debit must be refunded exactly once");
        _sessions.LeaveCalls.Should().ContainSingle(p => p == playerId);
        await ExpectNoEscrowLeftForStartupToRefund();
    }

    [Fact]
    public async Task AlreadyCancelledCallerToken_StillCompletes_DebitAndSeat_NeverForwardsTheToken()
    {
        // SpyChipsService.TryDebitAsync/AddChipsAsync both throw OperationCanceledException if
        // given an already-cancelled token (mirrors a real HttpClient call). If BuyInService
        // forwarded the caller's token instead of using CancellationToken.None internally, this
        // buy-in would blow up mid-sequence — debited-but-unseated or not debited at all.
        var table    = NewTable();
        var playerId = PlayerId.New();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await CreateService().BuyInAsync(
            table, playerId, 100m, "Играч", null, null, null, null, isBot: false, "join-table", cts.Token);

        result.Success.Should().BeTrue();
        table.Seats.Should().ContainSingle(s => s.PlayerId == playerId, "the seat must still be created");
        _chips.DebitCalls.Should().ContainSingle(c => c.PlayerId == playerId, "the debit must still go through");
        _chips.Calls.Should().BeEmpty("a successful buy-in never refunds");
    }
}

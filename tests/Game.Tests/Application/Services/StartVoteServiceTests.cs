using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Svara.Game.Hubs;

namespace Svara.Game.Tests.Application.Services;

/// <summary>
/// Once a vote is taken off the table, its clients must always hear how it ended: a failure
/// nobody announces leaves every popup stuck at 0s with nothing left on the server to close it.
/// </summary>
public sealed class StartVoteServiceTests
{
    private readonly TableManager   _tables     = new(new SpyShowdownService(new HandScorer()));
    private readonly IRoundStarter  _starter    = Substitute.For<IRoundStarter>();
    private readonly IClientProxy   _tableGroup = Substitute.For<IClientProxy>();
    private readonly StartVoteService _votes;
    private readonly Table    _table;
    private readonly PlayerId _requester = PlayerId.New();
    private readonly PlayerId _other     = PlayerId.New();

    public StartVoteServiceTests()
    {
        var hub = Substitute.For<IHubContext<GameHub>>();
        hub.Clients.Group(Arg.Any<string>()).Returns(_tableGroup);
        _votes = new StartVoteService(_tables, _starter, Substitute.For<ISeatRemovalService>(), hub,
            NullLogger<StartVoteService>.Instance);

        _table = _tables.CreateTable(TableRules.Default, _requester, "Админ", "маса");
        _table.Join(_requester, 500m);
        _table.Join(_other, 500m);
        _tables.TryRequestStart(_table.Id, _requester, "Иван", [_requester, _other]);
    }

    private Guid VoteId => _tables.GetStartVoteSnapshot(_table.Id)!.VoteId;

    [Fact]
    public async Task An_Unexpected_Failure_Still_Tells_The_Table_The_Round_Did_Not_Start()
    {
        _starter.StartAsync(_table, Arg.Any<IReadOnlyCollection<PlayerId>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("chips service down"));

        await _votes.FinalizeAsync(_table, VoteId);

        await _tableGroup.Received(1).SendCoreAsync("StartRoundCancelled", Arg.Any<object?[]>(), Arg.Any<CancellationToken>());
        _tables.GetStartVoteSnapshot(_table.Id).Should().BeNull();
    }

    [Fact]
    public async Task A_Round_That_Cannot_Start_Tells_The_Table_Why()
    {
        _starter.StartAsync(_table, Arg.Any<IReadOnlyCollection<PlayerId>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Нужни са поне 2 играча."));

        await _votes.FinalizeAsync(_table, VoteId);

        await _tableGroup.Received(1).SendCoreAsync("StartRoundCancelled", Arg.Any<object?[]>(), Arg.Any<CancellationToken>());
    }
}

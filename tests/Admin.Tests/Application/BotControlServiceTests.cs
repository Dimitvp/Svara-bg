using Svara.Admin.Application.Dtos;
using Svara.Admin.Application.Repositories;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Exceptions;

namespace Svara.Admin.Tests.Application;

public sealed class BotControlServiceTests
{
    private sealed class InMemorySettings : IBotTableSettingRepository
    {
        public List<BotTableSetting> Rows { get; } = [];
        public int Saves { get; private set; }

        public Task<List<BotTableSetting>> ListAsync(CancellationToken ct) => Task.FromResult(Rows.ToList());
        public Task<BotTableSetting?> FindAsync(string tableName, CancellationToken ct) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.TableName == tableName));
        public void Add(BotTableSetting setting) => Rows.Add(setting);
        public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 9, 26, 21, 0, 0, TimeSpan.Zero);
    }

    private readonly InMemorySettings _settings = new();
    private readonly IAuditLogService _audit    = Substitute.For<IAuditLogService>();

    private BotControlService Service() => new(_settings, _audit, new FixedTime());

    private static BotSyncRequest Report(params (string Name, int Capacity, int Humans, int Bots)[] tables) =>
        new(tables.Select(t => new BotTableReport(t.Name, t.Capacity, t.Humans, t.Bots)).ToList());

    [Fact]
    public async Task Tables_Reported_For_The_First_Time_Appear_With_All_Bots_Allowed()
    {
        var response = await Service().SyncAsync(Report(("Класика — 777 Цар", 3, 0, 3), ("Стандарт", 3, 1, 2)), default);

        response.Tables.Should().BeEquivalentTo([new BotTableLimit("Класика — 777 Цар", 3), new BotTableLimit("Стандарт", 3)]);
        _settings.Rows.Single(r => r.TableName == "Стандарт").HumansSeated.Should().Be(1);
    }

    [Fact]
    public async Task A_Limit_Set_By_An_Admin_Is_What_The_Bots_Get_Back()
    {
        await Service().SyncAsync(Report(("Стандарт", 3, 0, 3)), default);
        await Service().SetLimitAsync(Guid.NewGuid(), new SetBotLimitBody("Стандарт", 0), default);

        var response = await Service().SyncAsync(Report(("Стандарт", 3, 0, 3)), default);

        response.Tables.Should().ContainSingle().Which.MaxBots.Should().Be(0);
    }

    [Fact]
    public async Task Changing_A_Limit_Is_Audited_With_Before_And_After()
    {
        var admin = Guid.NewGuid();
        await Service().SyncAsync(Report(("Стандарт", 3, 0, 3)), default);

        await Service().SetLimitAsync(admin, new SetBotLimitBody("Стандарт", 1), default);

        await _audit.Received(1).RecordAsync(
            admin, Arg.Is("SetBotLimit"), Arg.Is("BotTable"), Arg.Is("Стандарт"), Arg.Is<string?>(r => r == null),
            Arg.Is<string>(m => m.Contains("\"from\":3") && m.Contains("\"to\":1")), Arg.Is<string?>(ip => ip == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_Table_The_Bots_Never_Reported_Cannot_Be_Limited()
    {
        var act = () => Service().SetLimitAsync(Guid.NewGuid(), new SetBotLimitBody("Няма такава", 0), default);

        await act.Should().ThrowAsync<BotTableNotFoundException>();
        await _audit.DidNotReceiveWithAnyArgs().RecordAsync(default, default!, default, default, default, default, default, default);
    }
}

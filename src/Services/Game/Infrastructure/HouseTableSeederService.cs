using Svara.Game.Application.Services;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Infrastructure;

/// <summary>
/// Creates the six permanent house tables on service startup.
/// House tables cannot be deleted or reconfigured by players.
/// </summary>
internal sealed class HouseTableSeederService : IHostedService
{
    private static readonly (ThreeSevensVariant Variant, bool TwoSevens, string Name)[] Configs =
    [
        (ThreeSevensVariant.SevensBeat, false, "Класика — 777 Цар"),
        (ThreeSevensVariant.SevensBeat, true,  "Класика — 777 + 77"),
        (ThreeSevensVariant.AcesBeat,   false, "Асовете Бият"),
        (ThreeSevensVariant.AcesBeat,   true,  "Асовете + 77"),
        (ThreeSevensVariant.Standard,   false, "Стандарт"),
        // Standard + twoSevens=true is forbidden: 2×7 (23 pts) would beat 3×7 (21 pts)
    ];

    private readonly ITableManager _tables;
    private readonly ILogger<HouseTableSeederService> _logger;

    public HouseTableSeederService(ITableManager tables, ILogger<HouseTableSeederService> logger)
    {
        _tables = tables;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var (variant, twoSevens, name) in Configs)
        {
            var rules = TableRules.Create(variant, twoSevens);
            var table = _tables.CreateHouseTable(rules, name);
            _logger.LogInformation(
                "House table {TableId} Name={Name} seeded: {Variant}, TwoSevens={TwoSevens}",
                table.Id.Value, table.Name, variant, twoSevens);
        }
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

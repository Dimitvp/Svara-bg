using Svara.Bots.Game;

namespace Svara.Bots;

/// <summary>
/// How many of one table's bots should be seated, from how many people sit there: all of them at
/// an empty table, and one fewer for every person who sits down. "All" is capped by the limit
/// admins set in the admin panel (0 turns the table's bots off). The bots leave in reverse order,
/// so the first ones listed are the last to go.
/// </summary>
internal sealed class TableRoster
{
    private readonly object _gate = new();
    private readonly string _tableName;
    private readonly IReadOnlyList<string> _accounts;
    private readonly CreatedTableOptions? _create;
    private TaskCompletionSource _changed = NewSignal();

    // Nobody sits before the first look at the table: people may already be there.
    private int? _humans;
    private bool _awaitsCreation;
    private int  _limit;
    private int  _desired;

    public TableRoster(string tableName, IReadOnlyList<string> accounts, CreatedTableOptions? create = null)
    {
        _tableName = tableName;
        _accounts  = accounts;
        _create    = create;
        _limit     = accounts.Count;
    }

    public string TableName => _tableName;
    public IReadOnlyList<string> Accounts => _accounts;

    /// <summary>The rules to create the table with, or null for a house table.</summary>
    public CreatedTableOptions? Create => _create;

    /// <summary>The bot that creates the table (when the bots do), and the last one to leave it.</summary>
    public string Owner => _accounts[0];

    /// <summary>This roster's table in Game's list, or null while it doesn't exist.</summary>
    public TableSummary? FindTable(IEnumerable<TableSummary> tables) => _create is null
        ? GameLobbyClient.PickHouseTable(tables, _tableName)
        : GameLobbyClient.PickCreatedTable(tables, _tableName, Owner);

    /// <summary>Raised whenever the number of wanted bots changes.</summary>
    public event Action? Changed;

    public int Desired { get { lock (_gate) return _desired; } }
    public int Limit   { get { lock (_gate) return _limit; } }

    internal static int DesiredBots(int humans, int capacity) =>
        Math.Max(0, capacity - Math.Max(0, humans));

    public void SetHumans(int humans) => Update(() =>
    {
        _humans         = humans;
        _awaitsCreation = false;
    });

    /// <summary>
    /// The table isn't in Game's list. A house table is Game's to create, so nothing changes; a
    /// table of the bots' own needs its owner, and only the owner, to come and create it.
    /// </summary>
    public void SetMissing()
    {
        if (_create is not null) Update(() => _awaitsCreation = true);
    }

    /// <summary>The admins' limit for this table (from Svara.Admin), clamped to the bots it has.</summary>
    public void SetLimit(int limit) => Update(() => _limit = Math.Clamp(limit, 0, _accounts.Count));

    private void Update(Action change)
    {
        TaskCompletionSource signal;
        lock (_gate)
        {
            change();
            var desired = CountDesired();
            if (desired == _desired) return;
            _desired = desired;
            signal   = _changed;
            _changed = NewSignal();
        }
        signal.TrySetResult();
        Changed?.Invoke();
    }

    private int CountDesired()
    {
        if (_awaitsCreation) return Math.Min(1, _limit);
        return _humans is { } humans ? DesiredBots(humans, _limit) : 0;
    }

    public bool IsWanted(string account)
    {
        lock (_gate) return IndexOf(account) < _desired;
    }

    public async Task WaitUntilWantedAsync(string account, CancellationToken ct)
    {
        while (true)
        {
            Task changed;
            lock (_gate)
            {
                if (IndexOf(account) < _desired) return;
                changed = _changed.Task;
            }
            await changed.WaitAsync(ct);
        }
    }

    private int IndexOf(string account)
    {
        for (var i = 0; i < _accounts.Count; i++)
            if (string.Equals(_accounts[i], account, StringComparison.OrdinalIgnoreCase)) return i;
        return int.MaxValue;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}

namespace Svara.Bots;

/// <summary>
/// How many of one table's bots should be seated, from how many people sit there: all of them at
/// an empty table, one fewer when a person sits down, none once there are two people. "All" is
/// capped by the limit admins set in the admin panel (0 turns the table's bots off). The bots
/// leave in reverse order, so the first ones listed are the last to go.
/// </summary>
internal sealed class TableRoster
{
    private readonly object _gate = new();
    private readonly string _tableName;
    private readonly IReadOnlyList<string> _accounts;
    private TaskCompletionSource _changed = NewSignal();

    // Nobody sits before the first look at the table: people may already be there.
    private int? _humans;
    private int  _limit;
    private int  _desired;

    public TableRoster(string tableName, IReadOnlyList<string> accounts)
    {
        _tableName = tableName;
        _accounts  = accounts;
        _limit     = accounts.Count;
    }

    public string TableName => _tableName;
    public IReadOnlyList<string> Accounts => _accounts;

    /// <summary>Raised whenever the number of wanted bots changes.</summary>
    public event Action? Changed;

    public int Desired { get { lock (_gate) return _desired; } }
    public int Limit   { get { lock (_gate) return _limit; } }

    internal static int DesiredBots(int humans, int capacity) => humans switch
    {
        <= 0 => capacity,
        1    => Math.Max(0, capacity - 1),
        _    => 0,
    };

    public void SetHumans(int humans) => Update(() => _humans = humans);

    /// <summary>The admins' limit for this table (from Svara.Admin), clamped to the bots it has.</summary>
    public void SetLimit(int limit) => Update(() => _limit = Math.Clamp(limit, 0, _accounts.Count));

    private void Update(Action change)
    {
        TaskCompletionSource signal;
        lock (_gate)
        {
            change();
            var desired = _humans is { } humans ? DesiredBots(humans, _limit) : 0;
            if (desired == _desired) return;
            _desired = desired;
            signal   = _changed;
            _changed = NewSignal();
        }
        signal.TrySetResult();
        Changed?.Invoke();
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

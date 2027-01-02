using System.Security.Cryptography;
using System.Text;
using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Aggregates;

public sealed class Table
{
    private readonly List<Seat> _seats = [];
    private readonly List<TableObserver> _observers = [];
    private readonly IShowdownService _showdownService;
    private readonly object _lock = new();
    private int _dealerIndex;

    public TableId Id { get; } = TableId.New();
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
    public PlayerId CreatorId { get; }
    public string CreatorName { get; }
    public PlayerId AdminId { get; private set; }
    public TableRules Rules { get; private set; }
    public Round? CurrentRound { get; private set; }
    public string? Password { get; }

    /// <summary>
    /// True when the table is public, or <paramref name="candidate"/> is its password. Compared in
    /// constant time, so response timing reveals nothing about how much of a guess was right.
    /// </summary>
    public bool AcceptsPassword(string? candidate)
    {
        if (Password is null) return true;
        if (candidate is null) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Password), Encoding.UTF8.GetBytes(candidate));
    }
    public bool IsHouseTable { get; }
    public string Name { get; }

    /// <summary>True while the table's admin is a seated bot: nobody is there to answer requests for approval.</summary>
    public bool IsRunByBot { get { lock (_lock) { return _seats.Any(s => s.PlayerId == AdminId && s.IsBot); } } }
    public int HandsPlayed { get; private set; }
    public decimal? LastPotWon { get; private set; }
    public decimal? BiggestPotToday { get; private set; }
    private DateTime _biggestPotDate = DateTime.UtcNow.Date;

    private readonly HashSet<PlayerId> _bannedPlayers = [];

    // Returns a point-in-time snapshot so callers can iterate without holding the lock.
    public IReadOnlyList<Seat> Seats { get { lock (_lock) { return _seats.ToList(); } } }

    public IReadOnlyList<PlayerId> BannedPlayerIds { get { lock (_lock) { return _bannedPlayers.ToList(); } } }

    public bool IsBanned(PlayerId playerId) { lock (_lock) { return _bannedPlayers.Contains(playerId); } }

    public bool AllowKibik => Rules.AllowKibik;

    public IReadOnlyList<TableObserver> Observers { get { lock (_lock) { return _observers.ToList(); } } }

    public bool IsObserver(PlayerId playerId) { lock (_lock) { return _observers.Any(o => o.PlayerId == playerId); } }

    /// <summary>
    /// Everyone entitled to the table's chat: every seated player — whatever the seat's status,
    /// including Disconnected during the grace period — and every approved observer. Pending
    /// observers (private table, not yet approved by the admin) are not participants.
    /// </summary>
    public IReadOnlyList<PlayerId> ParticipantIds()
    {
        lock (_lock)
        {
            return _seats.Select(s => s.PlayerId)
                .Concat(_observers.Where(o => o.IsApproved).Select(o => o.PlayerId))
                .Distinct()
                .ToList();
        }
    }

    public TableObserver? GetObserver(PlayerId playerId)
    { lock (_lock) { return _observers.FirstOrDefault(o => o.PlayerId == playerId); } }

    /// <summary>
    /// Adds a Кибик observer. Auto-approves for house/public tables; creates a pending entry for private tables.
    /// </summary>
    public TableObserver AddObserver(PlayerId playerId, string displayName, string? avatarUrl)
    {
        lock (_lock)
        {
            if (!Rules.AllowKibik)
                throw new InvalidOperationException("Тази маса не позволява кибици.");
            if (IsBanned(playerId))
                throw new InvalidOperationException("Забранен си от тази маса.");
            if (_seats.Any(s => s.PlayerId == playerId))
                throw new InvalidOperationException("Вече си на тази маса като играч.");
            if (_observers.Any(o => o.PlayerId == playerId))
                throw new InvalidOperationException("Вече гледаш тази маса.");

            // Auto-approve for house and public tables; private tables require admin approval.
            var autoApprove = IsHouseTable || Password is null;
            var observer    = new TableObserver(playerId, displayName, avatarUrl, autoApprove);
            _observers.Add(observer);
            return observer;
        }
    }

    /// <summary>Admin approves a pending Кибик observer on a private table.</summary>
    public TableObserver ApproveObserver(PlayerId adminId, PlayerId observerId)
    {
        lock (_lock)
        {
            if (adminId != AdminId)
                throw new InvalidOperationException("Само администраторът може да одобрява кибици.");
            var observer = _observers.FirstOrDefault(o => o.PlayerId == observerId)
                ?? throw new InvalidOperationException("Кибикът не чака одобрение на тази маса.");
            observer.Approve();
            return observer;
        }
    }

    public bool RemoveObserver(PlayerId playerId)
    {
        lock (_lock)
        {
            var observer = _observers.FirstOrDefault(o => o.PlayerId == playerId);
            if (observer is null) return false;
            _observers.Remove(observer);
            return true;
        }
    }

    public Table(TableRules rules, IShowdownService showdownService, PlayerId creatorId,
                 string creatorName = "Играч", string? password = null, bool isHouseTable = false,
                 string name = "")
    {
        Rules            = rules;
        _showdownService = showdownService;
        CreatorId        = creatorId;
        CreatorName      = creatorName;
        AdminId          = creatorId;
        Password         = password;
        IsHouseTable     = isHouseTable;
        Name             = string.IsNullOrWhiteSpace(name) ? Id.Value.ToString()[^5..].ToUpperInvariant() : name.Trim();
    }

    public Seat Join(
        PlayerId playerId,
        decimal  chips,
        string   displayName   = "Играч",
        string?  avatarUrl     = null,
        int?     avatarOffsetX = null,
        int?     avatarOffsetY = null,
        int?     avatarZoom    = null,
        bool     isBot         = false)
    {
        lock (_lock)
        {
            if (_seats.Count >= Rules.MaxPlayers)
                throw new InvalidOperationException($"Масата е пълна (максимум {Rules.MaxPlayers} играча).");
            if (_seats.Any(s => s.PlayerId == playerId))
                throw new InvalidOperationException("Играчът вече е на тази маса.");
            // E1: a buy-in barely above the ante lets a player go broke after a single hand and
            // force the whole table into Svetlo — require at least 5× the ante as a cushion.
            var minBuyIn = Rules.AnteAmount * 5;
            if (chips < minBuyIn)
                throw new InvalidOperationException(
                    $"Трябва да донесеш поне {minBuyIn:0.##} стотинки (5× антето), за да се присъединиш.");

            var company = new TableCompany(Bots: _seats.Count(s => s.IsBot), People: _seats.Count(s => !s.IsBot));
            var seat = new Seat(playerId, FindAvailablePositionLocked(), chips, displayName,
                avatarUrl, avatarOffsetX, avatarOffsetY, avatarZoom, isBot, company);
            _seats.Add(seat);
            return seat;
        }
    }

    public bool UpdateSeatAvatar(PlayerId playerId, string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        lock (_lock)
        {
            var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId);
            if (seat is null) return false;
            seat.UpdateAvatar(avatarUrl, offsetX, offsetY, zoom);
            return true;
        }
    }

    public void UpdateRules(PlayerId requesterId, TableRules newRules)
    {
        lock (_lock)
        {
            if (IsHouseTable)
                throw new InvalidOperationException("Настройките на официалните маси не могат да се променят.");
            if (requesterId != AdminId)
                throw new InvalidOperationException("Само администраторът на масата може да промени настройките.");
            if (CurrentRound is { Phase: not RoundPhase.Complete })
                throw new InvalidOperationException("Настройките не могат да се променят по време на активен рунд.");
            Rules = newRules;
        }
    }

    public void Leave(PlayerId playerId)
    {
        lock (_lock) { LeaveLocked(playerId); }
    }

    public void Kick(PlayerId requesterId, PlayerId targetId)
    {
        lock (_lock)
        {
            if (IsHouseTable)
                throw new InvalidOperationException("Играчи не могат да бъдат изгонвани от официални маси.");
            if (requesterId != AdminId)
                throw new InvalidOperationException("Само администраторът може да изгони играч.");
            if (targetId == requesterId)
                throw new InvalidOperationException("Не можеш да изгониш себе си от масата.");
            LeaveLocked(targetId);
        }
    }

    public void Ban(PlayerId requesterId, PlayerId targetId)
    {
        lock (_lock)
        {
            if (IsHouseTable)
                throw new InvalidOperationException("Играчи не могат да бъдат забранявани от официални маси.");
            if (requesterId != AdminId)
                throw new InvalidOperationException("Само администраторът може да забрани играч.");
            if (targetId == requesterId)
                throw new InvalidOperationException("Не можеш да забраниш себе си от масата.");
            _bannedPlayers.Add(targetId);
            LeaveLocked(targetId);
        }
    }

    public Seat? FindSeat(PlayerId playerId)
    {
        lock (_lock) { return _seats.FirstOrDefault(s => s.PlayerId == playerId); }
    }

    private void LeaveLocked(PlayerId playerId)
    {
        var seat = FindSeatLocked(playerId);

        // BUG-10: fold so the active-player set stays consistent mid-round, and take the player
        // out of the turn order — otherwise the round keeps waiting for a turn nobody will take.
        if (CurrentRound is not null
            && CurrentRound.Phase is not RoundPhase.Complete and not RoundPhase.Svarka)
        {
            if (seat.Status is SeatStatus.Active or SeatStatus.Disconnected)
                seat.Fold();
            CurrentRound.WithdrawPlayer(playerId);
        }

        // Transfer admin to another seated player before removing the leaving seat.
        // If the table will become empty reset to the original creator so they regain
        // admin the next time they rejoin an otherwise empty table.
        if (playerId == AdminId)
        {
            var next = _seats.FirstOrDefault(s => s.PlayerId != playerId);
            AdminId = next?.PlayerId ?? CreatorId;
        }

        _seats.Remove(seat);

        // Reset the round when the table becomes empty so the next StartRound can begin cleanly
        if (_seats.Count == 0)
            CurrentRound = null;
    }

    /// <summary>
    /// Starts a new round. Every seat resets first (clearing any stale hand from the last
    /// round they played), then all non-broke seats join the round, except any listed in
    /// <paramref name="sittingOut"/> — players who declined or didn't respond to a
    /// start-round vote. They stay seated as <see cref="SeatStatus.Waiting"/> and are
    /// asked again for the next round.
    /// </summary>
    public Round StartRound(IReadOnlyCollection<PlayerId>? sittingOut = null)
    {
        lock (_lock)
        {
            if (_seats.Count < 2)
                throw new InvalidOperationException("Нужни са поне 2 играча за начало на рунд.");
            if (CurrentRound is { Phase: not RoundPhase.Complete })
                throw new InvalidOperationException("Текущият рунд все още не е завършен.");

            foreach (var seat in _seats)
                seat.ResetForNewRound();

            // GAME-05: exclude broke players from the round
            var activeSeats = _seats
                .Where(s => s.Status is not SeatStatus.Out)
                .Where(s => sittingOut is null || !sittingOut.Contains(s.PlayerId))
                .ToList();
            if (activeSeats.Count < 2)
                throw new InvalidOperationException(
                    "Нужни са поне 2 играча с достатъчно стотинки за начало на рунд.");

            var dealerPosition = _dealerIndex % _seats.Count;
            _dealerIndex++;
            HandsPlayed++;

            CurrentRound = Round.Begin(dealerPosition, activeSeats, Rules, _showdownService);
            return CurrentRound;
        }
    }

    /// <summary>
    /// Begins a Svarka continuation round.
    /// Tied players stay free; joining players pay pot ÷ tiedCount each.
    /// All participating players receive new cards from a fresh deck.
    /// </summary>
    public Round ContinueSvarka(
        IReadOnlyList<PlayerId> tiedPlayers,
        IReadOnlyList<PlayerId> joiningPlayers)
    {
        lock (_lock)
        {
            if (CurrentRound is not { Phase: RoundPhase.Svarka })
                throw new InvalidOperationException("Сварката може да продължи само от рунд в сварка фаза.");

            var pot      = CurrentRound.Pot;
            var entryFee = pot.SvarkaCost(tiedPlayers.Count);

            foreach (var playerId in joiningPlayers)
            {
                var seat = FindSeatLocked(playerId);
                seat.PlaceBet(entryFee);
                pot = pot.Add(playerId, entryFee);
            }

            // Reset ALL seats — clears hands and card-reveal state from the previous round.
            // Non-participating players sit out but must not carry stale revealed cards.
            foreach (var seat in _seats)
                seat.ResetForNewRound();

            var participating = tiedPlayers.Concat(joiningPlayers).ToHashSet();
            var participatingSeats = _seats
                .Where(s => participating.Contains(s.PlayerId))
                .ToList();

            var dealerPosition = _dealerIndex % _seats.Count;
            _dealerIndex++;

            CurrentRound = Round.BeginSvarka(dealerPosition, participatingSeats, pot, Rules, _showdownService);
            CurrentRound.DealCards(participatingSeats);
            return CurrentRound;
        }
    }

    /// <summary>
    /// The player's chips as they stood when the hand in progress began (for a Svarka chain: when
    /// its first hand began) — their stack plus whatever they have in the pot that has not been
    /// paid out. Bets only move chips from the stack to the pot, so this stays constant while a
    /// hand is played and changes only when a pot is paid out. It is what the player is owed if
    /// the hand is voided.
    /// </summary>
    public decimal StackAtHandStart(PlayerId playerId)
    {
        lock (_lock) { return StackAtHandStartLocked(FindSeatLocked(playerId)); }
    }

    /// <summary><see cref="StackAtHandStart"/> for every seated player.</summary>
    public IReadOnlyList<SeatStack> StacksAtHandStart()
    {
        lock (_lock) { return _seats.Select(s => new SeatStack(s.PlayerId, StackAtHandStartLocked(s))).ToList(); }
    }

    /// <summary>
    /// Voids the hand in progress — no winner is decided — and empties the table: every seated
    /// player leaves with exactly their <see cref="StackAtHandStart"/>. Returns what each is owed.
    /// Chips of players who already left mid-hand stay forfeited, as they would in play.
    /// </summary>
    public IReadOnlyList<SeatStack> VoidHandAndEmpty()
    {
        lock (_lock)
        {
            var stacks = _seats.Select(s => new SeatStack(s.PlayerId, StackAtHandStartLocked(s))).ToList();
            _seats.Clear();
            CurrentRound = null;
            return stacks;
        }
    }

    private decimal StackAtHandStartLocked(Seat seat) =>
        seat.Chips + (CurrentRound?.UnsettledContributionOf(seat.PlayerId) ?? 0m);

    /// <summary>
    /// Ends a Svarka that <paramref name="winnerId"/> is the only one left to play: they win the pot.
    /// See <see cref="Round.AwardSvarkaUncontested"/>.
    /// </summary>
    public void AwardSvarkaUncontested(PlayerId winnerId)
    {
        lock (_lock)
        {
            var round = CurrentRound ?? throw new InvalidOperationException("Няма активен рунд на тази маса.");
            round.AwardSvarkaUncontested(FindSeatLocked(winnerId));
        }
    }

    /// <summary>
    /// Voids a Svarka nobody is left to play (see <see cref="Round.VoidSvarka"/>). Seated
    /// contributors get their share straight back into their stack; returns what is owed to
    /// contributors who have left the table, for the caller to pay into their accounts.
    /// </summary>
    public IReadOnlyList<SeatStack> VoidSvarka()
    {
        lock (_lock)
        {
            var round = CurrentRound ?? throw new InvalidOperationException("Няма активен рунд на тази маса.");
            var owedToLeavers = new List<SeatStack>();
            foreach (var (playerId, amount) in round.VoidSvarka().Where(c => c.Value > 0))
            {
                var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId);
                if (seat is not null) seat.TakeBackFromVoidedPot(amount);
                else owedToLeavers.Add(new SeatStack(playerId, amount));
            }
            return owedToLeavers;
        }
    }

    /// <summary>
    /// Forcibly terminates an in-progress round that cannot complete normally (e.g. too few
    /// players remain to continue betting). Returns the total pot so the caller can credit the
    /// remaining/leaving player. Sets CurrentRound to null atomically to prevent double-distribution.
    /// Returns 0 when there is no active round or the round is already complete.
    /// </summary>
    public decimal AbandonCurrentRound()
    {
        lock (_lock)
        {
            if (CurrentRound is null || CurrentRound.Phase == RoundPhase.Complete)
                return 0m;
            var pot = CurrentRound.Pot.Total;
            CurrentRound = null;
            return pot;
        }
    }

    public void RecordPotWon(decimal amount)
    {
        LastPotWon = amount;
        var today = DateTime.UtcNow.Date;
        if (today != _biggestPotDate)
        {
            BiggestPotToday = amount;
            _biggestPotDate = today;
        }
        else
        {
            BiggestPotToday = BiggestPotToday is null
                ? amount
                : Math.Max(BiggestPotToday.Value, amount);
        }
    }

    private int FindAvailablePositionLocked()
    {
        var used = _seats.Select(s => s.Position).ToHashSet();
        for (var i = 0; i < Rules.MaxPlayers; i++)
            if (!used.Contains(i)) return i;
        throw new InvalidOperationException("Няма свободна позиция.");
    }

    public void MarkDisconnected(PlayerId playerId)
    {
        lock (_lock)
        {
            var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId);
            seat?.SetDisconnected();
        }
    }

    public void MarkReconnected(PlayerId playerId)
    {
        lock (_lock)
        {
            var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId);
            seat?.SetReconnected();
        }
    }

    private Seat FindSeatLocked(PlayerId playerId) =>
        _seats.FirstOrDefault(s => s.PlayerId == playerId)
        ?? throw new InvalidOperationException("Играчът не е на тази маса.");
}

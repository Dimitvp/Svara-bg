using Svara.Game.Domain.Entities;
using Svara.Game.Domain.Enums;
using Svara.Game.Domain.Services;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.Enums;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Aggregates;

public sealed class Round
{
    // BUG-2: SignalR processes each connection's messages sequentially, but different players
    // at the same table are separate connections handled concurrently. All state that betting
    // mutates (_activePlayers, _currentActorIndex, _currentBetLevel, Pot, Phase) is guarded by
    // this monitor. `lock` is reentrant, so a guarded method may call a guarded getter on the
    // same thread. No `await` runs inside the lock, and Round never calls back into Table, so
    // the fixed lock order (Table._lock → Round._gate) cannot deadlock.
    private readonly object _gate = new();

    private readonly Deck _deck;
    private readonly IShowdownService _showdownService;
    private readonly int _maxBlindBets;
    private int _blindBetCount;

    // Stored so TransitionToNormalBet can read current ChipsWagered per seat
    private readonly IReadOnlyList<Seat> _activeSeats;

    // Turn order: player IDs in clockwise order starting from left of dealer
    private readonly List<PlayerId> _turnOrder;
    private int _currentActorIndex;

    // Blind phase: enforces first-blind >= ante and doubling rule for subsequent bets
    private readonly decimal _anteAmount;
    private decimal _lastBlindAmount;

    // Normal/Light phase: enforces call amount
    private decimal _currentBetLevel;
    private HashSet<PlayerId>? _activePlayers;

    public Guid RoundId { get; } = Guid.NewGuid();
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    public RoundPhase Phase { get; private set; }
    public Pot Pot { get; private set; }
    public int DealerPosition { get; }

    /// <summary>
    /// True when all active players have matched the current bet (no one left to act)
    /// and there is no single auto-winner. The Hub should trigger showdown when this is true.
    /// </summary>
    public bool IsBettingComplete
    {
        get
        {
            lock (_gate)
                return Phase is RoundPhase.NormalBet or RoundPhase.LightBet
                    && (_activePlayers == null || _activePlayers.Count == 0)
                    && AutoWinnerId is null;
        }
    }

    /// <summary>
    /// True when the hand has nothing left to bet on and must be settled now: either one player
    /// is left standing (<see cref="AutoWinnerId"/>) or every bet is matched (showdown).
    /// </summary>
    public bool IsReadyToComplete => AutoWinnerId is not null || IsBettingComplete;

    /// <summary>
    /// Set when every player except one has folded — the remaining player wins automatically.
    /// Non-null only during NormalBet and LightBet phases.
    /// </summary>
    public PlayerId? AutoWinnerId
    {
        get
        {
            if (Phase is not RoundPhase.NormalBet and not RoundPhase.LightBet)
                return null;
            var remaining = _activeSeats
                .Where(s => s.Status is SeatStatus.Active or SeatStatus.Light or SeatStatus.Disconnected)
                .ToList();
            return remaining.Count == 1 ? remaining[0].PlayerId : null;
        }
    }

    /// <summary>
    /// The player whose turn it is to act, or null when no actor is expected
    /// (Ante, Dealing, Showdown, Svarka, Complete phases).
    /// </summary>
    public PlayerId? CurrentActorId
    {
        get
        {
            lock (_gate)
                return Phase switch
                {
                    RoundPhase.BlindBet =>
                        _turnOrder.Count > 0 ? _turnOrder[_currentActorIndex % _turnOrder.Count] : null,
                    RoundPhase.NormalBet or RoundPhase.LightBet =>
                        _activePlayers?.Count > 0 ? _turnOrder[_currentActorIndex % _turnOrder.Count] : null,
                    _ => null
                };
        }
    }

    private Round(int dealerPosition, IReadOnlyList<Seat> activeSeats, TableRules rules,
                  IShowdownService showdownService, Pot? startingPot = null,
                  RoundPhase startPhase = RoundPhase.Ante)
    {
        _deck            = Deck.Shuffled();
        _showdownService = showdownService;
        _maxBlindBets    = activeSeats.Count * rules.MaxBlindCircles;
        _anteAmount      = rules.AnteAmount;
        DealerPosition   = dealerPosition;
        Phase            = startPhase;
        Pot              = startingPot ?? Pot.Empty();
        _activeSeats     = activeSeats;
        _turnOrder       = BuildTurnOrder(activeSeats, dealerPosition);
    }

    /// <summary>Starts a new round from Ante phase with an empty pot.</summary>
    public static Round Begin(int dealerPosition, IReadOnlyList<Seat> activeSeats,
                              TableRules rules, IShowdownService showdownService)
        => new(dealerPosition, activeSeats, rules, showdownService);

    /// <summary>
    /// Starts a Svarka continuation round — skips Ante, carries the pot forward,
    /// begins at Dealing with a fresh shuffled deck.
    /// </summary>
    public static Round BeginSvarka(int dealerPosition, IReadOnlyList<Seat> activeSeats,
                                    Pot carryoverPot, TableRules rules, IShowdownService showdownService)
        => new(dealerPosition, activeSeats, rules, showdownService,
               startingPot: carryoverPot, startPhase: RoundPhase.Dealing);

    public void CollectAntes(IReadOnlyList<Seat> seats, decimal anteAmount)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.Ante);
            foreach (var seat in seats)
            {
                seat.PlaceBet(anteAmount);
                Pot = Pot.Add(seat.PlayerId, anteAmount);
            }
            Phase = RoundPhase.Dealing;
        }
    }

    public void DealCards(IReadOnlyList<Seat> seats)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.Dealing);
            foreach (var seat in seats)
                seat.ReceiveHand(_deck.DealHand());
            Phase = RoundPhase.BlindBet;
        }
    }

    /// <summary>
    /// What <paramref name="playerId"/> may do right now and for how much — derived from the same
    /// helpers the betting methods below validate with. <see cref="LegalActions.None"/> when it is
    /// not their turn, they are not an active seat, or the phase has no player actions.
    /// </summary>
    public LegalActions GetLegalActions(PlayerId playerId)
    {
        lock (_gate)
        {
            if (CurrentActorId != playerId) return LegalActions.None;
            var seat = _activeSeats.FirstOrDefault(s => s.PlayerId == playerId);
            if (seat is not { Status: SeatStatus.Active }) return LegalActions.None;

            if (Phase == RoundPhase.BlindBet)
                return LegalActions.ForBlindBet(MinBlindAmount(), seat.Chips);

            var callAmount = CallAmountFor(seat);
            return LegalActions.ForBetting(
                callAmount, MinRaiseFor(callAmount), seat.Chips,
                lightAllowed: Phase == RoundPhase.NormalBet);
        }
    }

    public void PlaceBlindBet(Seat seat, decimal amount)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.BlindBet);
            EnsureCurrentActor(seat.PlayerId);

            if (amount < MinBlindAmount())
                throw new InvalidOperationException(_lastBlindAmount == 0
                    ? $"Сляпото залагане трябва да е поне {_anteAmount:0.##} стотинки (размерът на антето)."
                    : $"Сляпото залагане трябва да е поне {MinBlindAmount():0.##} " +
                      $"(двойно на предишното от {_lastBlindAmount:0.##}).");

            seat.PlaceBlindBet(amount);
            Pot = Pot.Add(seat.PlayerId, amount);
            _lastBlindAmount = amount;
            _blindBetCount++;
            _currentActorIndex++;

            if (_blindBetCount >= _maxBlindBets)
                TransitionToNormalBet();
        }
    }

    /// <summary>Only the current blind-betting actor may end the blind phase (SEC-04).</summary>
    public void EndBlindBetting(PlayerId actorId)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.BlindBet);
            EnsureCurrentActor(actorId);
            TransitionToNormalBet();
        }
    }

    public void DeclareLightBet(Seat seat)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.NormalBet);
            EnsureCurrentActor(seat.PlayerId);

            // Only allow light when the player genuinely cannot cover the call.
            var callAmount = CallAmountFor(seat);
            if (seat.Chips >= callAmount)
                throw new InvalidOperationException(
                    callAmount == 0m
                        ? "Няма залог за покриване — направи нормален залог или пасирай."
                        : $"Имаш {seat.Chips:0.##} стотинки и са необходими само {callAmount:0.##} за сравнение. " +
                          "Светло се обявява само при недостиг.");

            var allIn = seat.DeclareLight();
            Pot              = Pot.Add(seat.PlayerId, allIn);
            _currentBetLevel = Math.Max(_currentBetLevel, seat.ChipsWagered);
            _activePlayers?.Remove(seat.PlayerId);
            AdvanceToNextActiveActor();
            Phase = RoundPhase.LightBet;
            // Resolution is handled immediately by the Hub via ResolveSvetloOutcome —
            // no per-player betting actions take place in LightBet phase.
        }
    }

    public void PlaceBet(Seat seat, BetAction action, decimal amount)
    {
        lock (_gate)
        {
            EnsureBettingPhase();
            EnsureCurrentActor(seat.PlayerId);

            var callAmount = CallAmountFor(seat);

            if (action == BetAction.Fold)
            {
                if (callAmount == 0)
                {
                    // Check — player stays in the hand without paying; advance the turn
                    _activePlayers?.Remove(seat.PlayerId);
                    AdvanceToNextActiveActor();
                    return;
                }
                seat.Fold();
                _activePlayers?.Remove(seat.PlayerId);
                AdvanceToNextActiveActor();
                return;
            }

            if (action == BetAction.Call)
            {
                if (seat.Chips < callAmount)
                    throw new InvalidOperationException(
                        "Недостатъчно стотинки за сравнение. Обяви светло за all-in.");
                if (callAmount > 0)
                {
                    seat.PlaceBet(callAmount);
                    Pot = Pot.Add(seat.PlayerId, callAmount);
                }
                _activePlayers?.Remove(seat.PlayerId);
                AdvanceToNextActiveActor();
                return;
            }

            if (action == BetAction.Raise)
            {
                if (amount <= 0)
                    throw new ArgumentException("Размерът на повишението трябва да е положителен.", nameof(amount));
                if (amount < MinRaiseFor(callAmount))
                    throw new InvalidOperationException(
                        $"Повишението трябва да надвишава текущия залог от {_currentBetLevel:0.##}. " +
                        $"Минимум {MinRaiseFor(callAmount):0.##}.");
                seat.PlaceBet(amount);
                Pot              = Pot.Add(seat.PlayerId, amount);
                _currentBetLevel = seat.ChipsWagered;
                ResetActivePlayersForRaise(seat.PlayerId);
                return;
            }

            throw new ArgumentException($"Непознато действие: {action}.", nameof(action));
        }
    }

    /// <summary>
    /// A player left the table mid-hand (their seat is already folded): takes them out of the
    /// turn order so the turn never waits for them. If it was their turn, it passes to the next
    /// player still in the hand — or, when nobody is left to act, betting is complete.
    /// </summary>
    public void WithdrawPlayer(PlayerId playerId)
    {
        lock (_gate)
        {
            var leaverIndex = _turnOrder.IndexOf(playerId);
            if (leaverIndex < 0) return;

            // Blind betting lets the index run past the end (it is read modulo the count), and
            // the count is about to change: normalise it first.
            var current = _currentActorIndex % _turnOrder.Count;
            _turnOrder.RemoveAt(leaverIndex);
            _activePlayers?.Remove(playerId);

            if (_turnOrder.Count == 0)
            {
                _currentActorIndex = 0;
                return;
            }

            // Removing the leaver shifts everyone after them one place back; when the leaver was
            // the current actor, the same index now names the next player clockwise.
            if (leaverIndex < current) current--;
            current %= _turnOrder.Count;

            if (_activePlayers is { Count: > 0 } && !_activePlayers.Contains(_turnOrder[current]))
                current = FindActiveActorIndexFrom(current);

            _currentActorIndex = current;
        }
    }

    public ShowdownResult Showdown(IReadOnlyList<Seat> activeSeats, TableRules rules)
    {
        lock (_gate)
        {
            EnsureBettingPhase();
            Phase = RoundPhase.Showdown;

            var result = _showdownService.Evaluate(activeSeats, rules);
            Phase = result.IsSvarka ? RoundPhase.Svarka : RoundPhase.Complete;
            return result;
        }
    }

    /// <summary>
    /// Evaluates every active player's hand against the Svetlo group's score and routes to the
    /// correct outcome (Cases A–F from the canonical Svetlo state machine).
    /// Must be called immediately after <see cref="DeclareLightBet"/> (or, in a Svetlo-mode Svarka
    /// continuation, immediately after the new cards are dealt and the Svetlo seat is marked Light).
    /// </summary>
    /// <param name="svetloPlayerId">
    /// A player known to be in Light status. When several seats hit 0 chips in the same betting
    /// pass, <see cref="TryAutoSvetlo"/> declares all of them Light at once — this method then
    /// treats the whole Light group as ordinary contenders: the strongest hand among them is the
    /// bar everyone else (including the weaker Light hands) must beat or fold against, and it is
    /// that strongest hand's player that <see cref="SvetloOutcome.SvetloPlayerId"/> reports back.
    /// </param>
    public SvetloOutcome ResolveSvetloOutcome(PlayerId svetloPlayerId, TableRules rules)
    {
        lock (_gate)
        {
            var svetloSeat = _activeSeats.FirstOrDefault(s => s.PlayerId == svetloPlayerId)
                ?? throw new InvalidOperationException("Светло играчът не е намерен в активните места.");

            // Several seats may be Light at once (e.g. two players both hit 0 chips in the same
            // pass). Pick the strongest Light hand as the reference everyone else must beat —
            // the other Light seats fall into the comparison pool below like any other seat.
            var lightSeats = _activeSeats.Where(s => s.Status == SeatStatus.Light).ToList();
            var referenceSeat = lightSeats.Count > 1
                ? lightSeats.First(s => s.PlayerId == _showdownService.Evaluate(lightSeats, rules).Winners[0])
                : svetloSeat;
            var referencePlayerId = referenceSeat.PlayerId;

            // Evaluate only non-reference seats that are still in the hand.
            var otherActiveSeats = _activeSeats
                .Where(s => s.PlayerId != referencePlayerId
                         && s.Status is SeatStatus.Active or SeatStatus.Light)
                .ToList();

            var eval = _showdownService.EvaluateSvetlo(referenceSeat, otherActiveSeats, rules);

            // Force-fold every player whose hand cannot beat the reference — no input required.
            // This also eliminates any weaker Light seat, exactly like an ordinary challenger.
            foreach (var loser in eval.Losers)
                loser.ForceFold();

            var beaters = eval.Beaters;
            var tied    = eval.Tied;

            // ── Case A: nobody beats or ties → reference wins instantly ───────────
            if (beaters.Count == 0 && tied.Count == 0)
            {
                Phase = RoundPhase.Complete;
                return SvetloOutcome.SvetloWins(referencePlayerId, Pot.Total);
            }

            // ── Case F: mixed (some beat, some tied) → beaters win ────────────────
            if (beaters.Count >= 1 && tied.Count >= 1)
            {
                referenceSeat.ForceFold();
                foreach (var t in tied) t.ForceFold();
                return ContinueWithBeaters(beaters, referencePlayerId);
            }

            // ── Cases B / C: beaters only, no tied ────────────────────────────────
            if (beaters.Count >= 1)
            {
                referenceSeat.ForceFold();
                return ContinueWithBeaters(beaters, referencePlayerId);
            }

            // ── Cases D / E: tied only → Svarka in Svetlo mode ────────────────────
            Phase = RoundPhase.Svarka;
            var svarkaPlayerIds = new List<PlayerId> { referencePlayerId }
                .Concat(tied.Select(s => s.PlayerId))
                .ToList();
            var entryFee = Pot.SvarkaCost(svarkaPlayerIds.Count);
            return SvetloOutcome.Svarka(svarkaPlayerIds, referencePlayerId, Pot.Total, entryFee);
        }
    }

    /// <summary>
    /// If any active seat has 0 chips, skips the blind-betting phase entirely by transitioning
    /// directly to NormalBet. A 0-chip player cannot blind bet, and showing blind-bet options to
    /// any player at the table when someone has 0 chips would be misleading.
    /// Returns true if the phase was skipped.
    /// </summary>
    public bool SkipBlindPhaseIfAnyZeroChip()
    {
        lock (_gate)
        {
            if (Phase != RoundPhase.BlindBet) return false;
            if (!_activeSeats.Any(s => s.Status == SeatStatus.Active && s.Chips == 0)) return false;

            TransitionToNormalBet();
            return true;
        }
    }

    /// <summary>
    /// A6: If any active seat has 0 chips while still in BlindBet phase (e.g. a player's own
    /// blind bet exactly exhausted their stack), voids this hand's entire blind sub-round —
    /// refunds every blind bet placed so far by anyone, including the triggering seat's own,
    /// since a legitimate blind wager cannot coexist with a forced-open Svetlo reveal that
    /// nobody else got a fair chance to respond to — then transitions straight into LightBet
    /// with the 0-chip seat(s) marked Light (cards revealed, no chip cost via
    /// <see cref="Seat.RevealForSvetlo"/>) as the forced Svetlo reference for this hand.
    /// Returns the player IDs marked Light this way (empty if nothing triggered).
    /// </summary>
    public IReadOnlyList<PlayerId> TryAutoSvetloFromBlind()
    {
        lock (_gate)
        {
            if (Phase != RoundPhase.BlindBet) return [];

            var zeroSeats = _activeSeats
                .Where(s => s.Status == SeatStatus.Active && s.Chips == 0)
                .ToList();
            if (zeroSeats.Count == 0) return [];

            foreach (var seat in _activeSeats.Where(s => s.IsBlind))
            {
                var refunded = seat.RefundBlind();
                if (refunded > 0)
                    Pot = Pot.Subtract(seat.PlayerId, refunded);
            }

            TransitionToNormalBet();

            foreach (var seat in zeroSeats)
            {
                seat.RevealForSvetlo();
                _activePlayers?.Remove(seat.PlayerId);
            }
            Phase = RoundPhase.LightBet;
            return zeroSeats.Select(s => s.PlayerId).ToList();
        }
    }

    /// <summary>
    /// Checks for every Active seat with 0 chips that still OWES an action this betting round
    /// (i.e. is still in <see cref="_activePlayers"/>) and auto-declares each of them Svetlo at
    /// once, transitioning the phase to LightBet. A player with 0 chips cannot call or raise, so
    /// every such player reveals simultaneously — not just the first found.
    /// A player who reached 0 chips via their OWN legitimate covering Call/Raise this round has
    /// already acted (removed from <see cref="_activePlayers"/>) and must not be swept in here —
    /// the other players still get their normal turn to call or fold against that bet. Only once
    /// a later raise puts such a player back on the hook (and they genuinely cannot respond) do
    /// they qualify.
    /// Returns the player IDs of the auto-declared Svetlo players (empty if none found).
    /// </summary>
    public IReadOnlyList<PlayerId> TryAutoSvetlo()
    {
        lock (_gate)
        {
            if (Phase != RoundPhase.NormalBet) return [];

            var zeroSeats = _activeSeats
                .Where(s => s.Status == SeatStatus.Active && s.Chips == 0
                         && (_activePlayers?.Contains(s.PlayerId) ?? false))
                .ToList();
            if (zeroSeats.Count == 0) return [];

            foreach (var seat in zeroSeats)
            {
                seat.DeclareAutoSvetlo();
                _activePlayers?.Remove(seat.PlayerId);
            }
            Phase = RoundPhase.LightBet;
            return zeroSeats.Select(s => s.PlayerId).ToList();
        }
    }

    public void AwardPot(IReadOnlyList<Seat> winners)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.Complete);
            var share = Math.Round(Pot.Total / winners.Count, 2, MidpointRounding.AwayFromZero);
            foreach (var winner in winners)
                winner.CollectWinnings(share);
            IsPotAwarded = true;
        }
    }

    /// <summary>
    /// A Svarka only one player can still take part in (the other tied players left, nobody joined)
    /// cannot be played: that player wins the whole pot uncontested, as when everyone else folds.
    /// </summary>
    public void AwardSvarkaUncontested(Seat winner)
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.Svarka);
            Phase = RoundPhase.Complete;
            if (Pot.Total > 0) winner.CollectWinnings(Pot.Total);
            IsPotAwarded = true;
        }
    }

    /// <summary>
    /// A Svarka nobody can take part in (every tied player left, nobody joined) is voided: nobody
    /// wins, and every contributor — seated or not — is owed back exactly what they put in.
    /// </summary>
    public IReadOnlyDictionary<PlayerId, decimal> VoidSvarka()
    {
        lock (_gate)
        {
            EnsurePhase(RoundPhase.Svarka);
            Phase = RoundPhase.Complete;
            IsPotAwarded = true;
            return Pot.Contributions;
        }
    }

    /// <summary>
    /// Whether the pot has been paid out. A Complete round keeps its <see cref="Pot"/> for display,
    /// and a round can be Complete for a moment before <see cref="AwardPot"/> runs — only this says
    /// the chips have actually moved to the winners.
    /// </summary>
    public bool IsPotAwarded { get; private set; }

    /// <summary>
    /// What the player has in the pot that has not been paid out yet — the chips they would get back
    /// if this hand (for a Svarka chain: the whole chain) were voided now.
    /// </summary>
    public decimal UnsettledContributionOf(PlayerId playerId)
    {
        lock (_gate) { return IsPotAwarded ? 0m : Pot.ContributionOf(playerId); }
    }

    // ── private Svetlo helpers ────────────────────────────────────────────────

    private SvetloOutcome ContinueWithBeaters(IReadOnlyList<Seat> beaters, PlayerId svetloPlayerId)
    {
        var continuingIds = beaters.Select(s => s.PlayerId).ToList();

        // Single beater and no one else active → instant win, no more betting needed.
        if (beaters.Count == 1)
        {
            Phase = RoundPhase.Complete;
            return SvetloOutcome.SingleWinner(beaters[0].PlayerId, svetloPlayerId, Pot.Total);
        }

        // Multiple beaters → reset betting state and resume NormalBet between them.
        // _currentActorIndex already points at whoever was next in rotation when the
        // Светло player was removed (voluntary declare advances it; the zero-chip
        // auto-Светло path leaves it wherever normal betting had already reached).
        // Resume the scan from there instead of resetting to seat 0, so betting
        // continues clockwise from where it left off, skipping the Светло player and
        // any force-folded losers/tied players who are no longer in _activePlayers.
        _activePlayers = continuingIds.ToHashSet();
        _currentActorIndex = FindActiveActorIndexFrom(_currentActorIndex);
        Phase = RoundPhase.NormalBet;
        return SvetloOutcome.NormalContinue(continuingIds, svetloPlayerId);
    }

    // ── private helpers ───────────────────────────────────────────────────────

    // Chip amounts are kept to 2 decimals (pot shares round to 0.01), so the smallest
    // amount that "exceeds" the call is one hundredth more.
    private const decimal SmallestChipStep = 0.01m;

    // The first blind bet must be at least the ante; each next one at least double the previous.
    private decimal MinBlindAmount() => _lastBlindAmount == 0 ? _anteAmount : _lastBlindAmount * 2;

    private decimal CallAmountFor(Seat seat) => Math.Max(0m, _currentBetLevel - seat.ChipsWagered);

    // A raise must lift the player's total above the current bet level.
    private static decimal MinRaiseFor(decimal callAmount) => callAmount + SmallestChipStep;

    private static List<PlayerId> BuildTurnOrder(IReadOnlyList<Seat> seats, int dealerPosition)
    {
        var sorted    = seats.OrderBy(s => s.Position).ToList();
        var dealerIdx = sorted.FindIndex(s => s.Position == dealerPosition);
        if (dealerIdx < 0) dealerIdx = sorted.Count - 1;

        var order = new List<PlayerId>(sorted.Count);
        for (var i = 1; i <= sorted.Count; i++)
            order.Add(sorted[(dealerIdx + i) % sorted.Count].PlayerId);
        return order;
    }

    private void TransitionToNormalBet()
    {
        _currentBetLevel = _activeSeats.Count > 0
            ? _activeSeats.Max(s => s.ChipsWagered)
            : 0m;

        _activePlayers = _activeSeats
            .Where(s => s.Status is SeatStatus.Active or SeatStatus.Light)
            .Select(s => s.PlayerId)
            .ToHashSet();

        // The player who ends blind betting is already the current actor (either they
        // declined mid-circle, or blind betting exhausted its max circles and the turn
        // wrapped back to the original blind starter). Normal betting must resume from
        // them, not reset to the start of turn order — see BUG: blind-decline turn order.
        _currentActorIndex = FindActiveActorIndexFrom(_currentActorIndex);
        Phase = RoundPhase.NormalBet;
    }

    private void AdvanceToNextActiveActor()
    {
        if (_activePlayers is null || _activePlayers.Count == 0) return;

        for (var i = 1; i <= _turnOrder.Count; i++)
        {
            var candidate = (_currentActorIndex + i) % _turnOrder.Count;
            if (_activePlayers.Contains(_turnOrder[candidate]))
            {
                _currentActorIndex = candidate;
                return;
            }
        }
    }

    private int FindActiveActorIndexFrom(int startIndex)
    {
        for (var i = 0; i < _turnOrder.Count; i++)
        {
            var candidate = (startIndex + i) % _turnOrder.Count;
            if (_activePlayers!.Contains(_turnOrder[candidate]))
                return candidate;
        }
        return 0;
    }

    private void ResetActivePlayersForRaise(PlayerId raiser)
    {
        _activePlayers = _activeSeats
            .Where(s => s.Status == SeatStatus.Active && s.PlayerId != raiser)
            .Select(s => s.PlayerId)
            .ToHashSet();
        // _currentActorIndex still points at the raiser — advance clockwise to the next player
        // who must now respond to the raise, preserving seat order.
        AdvanceToNextActiveActor();
    }

    private void EnsureCurrentActor(PlayerId playerId)
    {
        var current = CurrentActorId;
        if (current is null || current.Value != playerId)
            throw new InvalidOperationException("Не е твой ред.");
    }

    private void EnsurePhase(RoundPhase expected)
    {
        if (Phase != expected)
            throw new InvalidOperationException(
                $"Очаквана фаза {expected}, но текущата е {Phase}.");
    }

    private void EnsureBettingPhase()
    {
        if (Phase is not RoundPhase.NormalBet and not RoundPhase.LightBet)
            throw new InvalidOperationException(
                $"Очаквана фаза NormalBet или LightBet, но текущата е {Phase}.");
    }
}

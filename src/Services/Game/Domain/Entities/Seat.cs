using Svara.Game.Domain.Enums;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Domain.Entities;

public sealed class Seat
{
    public PlayerId PlayerId    { get; }
    public DateTimeOffset JoinedAt { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DisconnectedAt { get; private set; }
    public DateTimeOffset? ReconnectedAt  { get; private set; }
    public string   DisplayName { get; }
    public string?  AvatarUrl   { get; private set; }
    public int?     AvatarOffsetX { get; private set; }
    public int?     AvatarOffsetY { get; private set; }
    public int?     AvatarZoom    { get; private set; }
    public int      Position    { get; }
    public decimal Chips { get; private set; }
    public decimal ChipsWagered { get; private set; }
    public IReadOnlyList<Card>? Hand { get; private set; }
    public SeatStatus Status { get; private set; }
    public bool CardsRevealed  { get; private set; }
    public bool RevealDeclined { get; private set; }
    public bool IsBlind { get; private set; }
    public decimal BlindBetAmount { get; private set; }

    /// <summary>A house bot (Svara.Bots) — shown with a "Бот" badge and left out of Stats.</summary>
    public bool IsBot { get; }

    /// <summary>Who already sat at the table when this player joined (for the bots metrics).</summary>
    public TableCompany CompanyAtJoin { get; }

    /// <summary>Hands this seat was dealt into since joining (Svarka continuations included).</summary>
    public int HandsPlayed { get; private set; }

    /// <summary>
    /// Start-round votes in a row this player was asked and never answered (neither yes nor no).
    /// A connected socket alone does not prove anyone is there: a phone or a forgotten browser
    /// tab can keep it open for days while nobody looks at the screen.
    /// </summary>
    public int UnansweredStartVotes { get; private set; }

    /// <summary>Unanswered start-round votes in a row after which the seat counts as abandoned.</summary>
    public const int MaxUnansweredStartVotes = 3;

    /// <summary>Nobody has answered this seat's last <see cref="MaxUnansweredStartVotes"/> start-round votes.</summary>
    public bool IsAbandoned => UnansweredStartVotes >= MaxUnansweredStartVotes;

    public bool IsActive => Status is SeatStatus.Active or SeatStatus.Light;

    public Seat(
        PlayerId playerId,
        int      position,
        decimal  chips,
        string   displayName   = "Играч",
        string?  avatarUrl     = null,
        int?     avatarOffsetX = null,
        int?     avatarOffsetY = null,
        int?     avatarZoom    = null,
        bool     isBot         = false,
        TableCompany? companyAtJoin = null)
    {
        if (position is < 0 or > 8)
            throw new ArgumentOutOfRangeException(nameof(position), "Позицията трябва да е между 0 и 8.");
        if (chips <= 0)
            throw new ArgumentException("Стотинките трябва да са положително число.", nameof(chips));

        PlayerId      = playerId;
        DisplayName   = string.IsNullOrWhiteSpace(displayName) ? "Играч" : displayName;
        AvatarUrl     = avatarUrl;
        AvatarOffsetX = avatarOffsetX;
        AvatarOffsetY = avatarOffsetY;
        AvatarZoom    = avatarZoom;
        IsBot         = isBot;
        CompanyAtJoin = companyAtJoin ?? TableCompany.Nobody;
        Position      = position;
        Chips         = chips;
        Status        = SeatStatus.Waiting;
    }

    public void ReceiveHand(IReadOnlyList<Card> cards)
    {
        if (cards.Count != 3)
            throw new ArgumentException("Ръката трябва да съдържа точно 3 карти.", nameof(cards));

        Hand   = cards;
        Status = SeatStatus.Active;
        HandsPlayed++;
    }

    public void PlaceBet(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Размерът на залога трябва да е положителен.", nameof(amount));
        if (amount > Chips)
            throw new InvalidOperationException(
                $"Недостатъчно стотинки. Имаш {Chips:0.##}, опит за залог от {amount:0.##}.");

        Chips        -= amount;
        ChipsWagered += amount;
    }

    /// <summary>
    /// Places a bet during the blind-betting round. Behaves like <see cref="PlaceBet"/> but
    /// also marks the seat as having gone blind, for display purposes (e.g. a "blind" ribbon
    /// over the player's avatar). Cleared on <see cref="Fold"/>, <see cref="ForceFold"/>, and
    /// <see cref="ResetForNewRound"/>.
    /// </summary>
    public void PlaceBlindBet(decimal amount)
    {
        PlaceBet(amount);
        IsBlind         = true;
        BlindBetAmount += amount;
    }

    public decimal DeclareLight()
    {
        if (Status != SeatStatus.Active)
            throw new InvalidOperationException("Само активен играч може да обяви светло.");
        if (Chips <= 0)
            throw new InvalidOperationException("Играчът няма стотинки.");

        var allIn     = Chips;
        Chips        -= allIn;
        ChipsWagered += allIn;
        Status        = SeatStatus.Light;
        return allIn;
    }

    /// <summary>
    /// Automatically declares this seat as Svetlo when chips reached 0 (e.g. after paying ante).
    /// Unlike <see cref="DeclareLight"/>, there are no remaining chips to add to the pot.
    /// </summary>
    public void DeclareAutoSvetlo()
    {
        if (Status != SeatStatus.Active)
            throw new InvalidOperationException("Само активен играч може да бъде обявен за Светло.");
        if (Chips != 0)
            throw new InvalidOperationException("Авто-Светло се обявява само при 0 стотинки.");
        Status = SeatStatus.Light;
    }

    /// <summary>
    /// Returns this hand's blind bet (if any) back into <see cref="Chips"/> and clears the blind
    /// markers. Used when a mid-blind-phase 0-chip event voids the whole hand's blind sub-round
    /// (a legitimate blind wager cannot coexist with a forced-open Svetlo reveal nobody else got
    /// a fair chance to respond to). Returns the refunded amount (0 if the seat never went blind).
    /// </summary>
    public decimal RefundBlind()
    {
        var amount = BlindBetAmount;
        if (amount > 0)
        {
            Chips        += amount;
            ChipsWagered -= amount;
        }
        ClearBlind();
        return amount;
    }

    public void Fold()
    {
        // A disconnected player still holds their place in the hand during the grace period, so
        // the turn timeout must be able to fold them like anyone else.
        if (Status is not SeatStatus.Active and not SeatStatus.Disconnected)
            throw new InvalidOperationException("Само активен играч може да пасира.");

        Status = SeatStatus.Folded;
        ClearBlind();
    }

    /// <summary>
    /// Immediately folds this seat as part of the Svetlo resolution — works for both Active and Light seats.
    /// Used to eliminate players who cannot beat the Svetlo score.
    /// </summary>
    public void ForceFold()
    {
        if (Status is not SeatStatus.Active and not SeatStatus.Light)
            throw new InvalidOperationException(
                "Само активен или Светло играч може да бъде принудително пасиран.");
        Status = SeatStatus.Folded;
        ClearBlind();
    }

    /// <summary>
    /// Reveals this player's hand (sets status to Light) without touching chips.
    /// Used in Svetlo-mode Svarka continuations where the Svetlo player's cards
    /// are dealt face-up without a new all-in declaration.
    /// </summary>
    public void RevealForSvetlo()
    {
        if (Status != SeatStatus.Active)
            throw new InvalidOperationException(
                "Само активен играч може да разкрие картите за Светло.");
        Status = SeatStatus.Light;
    }

    public void RevealCards()
    {
        if (Hand is null)
            throw new InvalidOperationException("Играчът няма карти за разкриване.");
        if (Status == SeatStatus.Folded)
            throw new InvalidOperationException("Пасирал играч не може да разкрие картите си.");

        CardsRevealed = true;
    }

    public void DeclineReveal()
    {
        RevealDeclined = true;
    }

    public void SetDisconnected()
    {
        if (Status is SeatStatus.Active or SeatStatus.Light)
        {
            Status = SeatStatus.Disconnected;
            DisconnectedAt = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>
    /// How long this seat is still held for its disconnected player, or null when the player
    /// is not disconnected. Never negative: the seat is released shortly after it hits zero.
    /// </summary>
    public TimeSpan? DisconnectGraceRemaining(TimeSpan gracePeriod, DateTimeOffset now)
    {
        if (Status != SeatStatus.Disconnected || DisconnectedAt is not { } disconnectedAt) return null;
        var remaining = disconnectedAt + gracePeriod - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public void SetReconnected()
    {
        if (Status == SeatStatus.Disconnected)
        {
            Status = SeatStatus.Active;
            ReconnectedAt = DateTimeOffset.UtcNow;
        }
    }

    public void CollectWinnings(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумата на печалбата трябва да е положителна.", nameof(amount));

        Chips += amount;
    }

    /// <summary>Takes back chips this player put into a pot that was voided.</summary>
    public void TakeBackFromVoidedPot(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумата трябва да е положителна.", nameof(amount));

        Chips += amount;
    }

    public void UpdateAvatar(string? avatarUrl, int? offsetX, int? offsetY, int? zoom)
    {
        AvatarUrl     = avatarUrl;
        AvatarOffsetX = offsetX;
        AvatarOffsetY = offsetY;
        AvatarZoom    = zoom;
    }

    /// <summary>The player answered a start-round vote (yes or no): someone is at the screen.</summary>
    public void AnswerStartVote() => UnansweredStartVotes = 0;

    /// <summary>A start-round vote this player was asked closed without their answer.</summary>
    public void MissStartVote() => UnansweredStartVotes++;

    public void ResetForNewRound()
    {
        Hand           = null;
        ChipsWagered   = 0;
        CardsRevealed  = false;
        RevealDeclined = false;
        ClearBlind();
        // Disconnected is treated the same as Active — seat keeps its place when chips remain.
        Status = Chips > 0 ? SeatStatus.Waiting : SeatStatus.Out;
    }

    private void ClearBlind()
    {
        IsBlind        = false;
        BlindBetAmount = 0;
    }
}

import { Component, Input, Output, EventEmitter, OnChanges, OnDestroy, ChangeDetectorRef, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TableStateDto, SeatDto, LegalActionsDto } from '../shared/models/game-state.model';
import { ViewportService } from '../shared/services/viewport.service';
import { BetAmountStepperComponent } from './bet-amount-stepper/bet-amount-stepper';
import { SoundService } from '../shared/services/sound.service';

// Must match GameLimits.SvarkaJoinTimeoutSeconds on the server — the tied player's local
// "ready" gate before ContinueSvarka becomes clickable mirrors the real window every
// non-tied seated player gets to decide whether to buy in.
const SVARKA_JOIN_TIMEOUT_SECONDS = 15;

// How long the "Нов кръг" button stays hidden after a round completes, so every player
// has time to see the revealed cards and the win/lose banner before anyone can rush on.
const ROUND_COMPLETE_DELAY_SECONDS = 10;

// The clock ticks audibly for the last seconds of the player's move.
const TICKING_SECONDS = 5;

@Component({
  selector: 'app-betting-hud',
  imports:  [FormsModule, BetAmountStepperComponent],
  templateUrl: './betting-hud.html',
  styleUrl:    './betting-hud.scss',
})
export class BettingHudComponent implements OnChanges, OnDestroy {
  @Input() tableState: TableStateDto | null = null;
  @Input() myPlayerId: string = '';
  @Input() isActing = false;
  @Input() svarkaJoinWindow: { entryFee: number; timeoutSeconds: number } | null = null;
  @Input() svarkaJoinCountdown = 0;
  // True while the parent's win/tie result banner is still on screen — the round-complete
  // countdown below must not start until it goes away, so slower readers aren't rushed.
  @Input() resultBannerShowing = false;

  @Output() startRound          = new EventEmitter<void>();
  @Output() requestStartRound   = new EventEmitter<void>();
  @Output() blindBet            = new EventEmitter<number>();
  @Output() skipBlind           = new EventEmitter<void>();
  @Output() fold                = new EventEmitter<void>();
  @Output() call                = new EventEmitter<number>();
  @Output() raise               = new EventEmitter<number>();
  @Output() light               = new EventEmitter<void>();
  @Output() showdown            = new EventEmitter<void>();
  @Output() continueSvarka      = new EventEmitter<string[]>();
  @Output() registerSvarkaJoin  = new EventEmitter<boolean>();

  private readonly _cdr = inject(ChangeDetectorRef);
  private readonly _sound = inject(SoundService);

  // A portrait phone gets − / + steppers for amounts instead of number fields.
  readonly portrait = inject(ViewportService).isPhonePortrait;

  // ── Amount inputs ─────────────────────────────────────────────────────────────
  blindAmount  = 0;
  raiseAmount  = 0;
  joinSvarka   = false;
  countdown    = 0;

  // Seconds remaining before tied player can continue the svarka (gives non-tied players time to decide)
  svarkaReadyIn = 0;
  private _svarkaReadyHandle: ReturnType<typeof setInterval> | null = null;

  // Seconds remaining before "Нов кръг" appears after a round completes.
  roundCompleteReadyIn = 0;
  private _roundCompleteHandle: ReturnType<typeof setInterval> | null = null;
  // Guards against restarting the countdown on every ngOnChanges tick while it's running.
  private _roundCompleteTimerStarted = false;

  private _timerHandle: ReturnType<typeof setInterval> | null = null;
  private _prevIsMyTurn = false;
  private _prevPhase = '';

  // ── Derived state ─────────────────────────────────────────────────────────────

  get phase():  string           { return this.tableState?.phase ?? 'None'; }
  get mySeat(): SeatDto | undefined { return this.tableState?.seats.find(s => s.playerId === this.myPlayerId); }
  get seated(): boolean          { return !!this.mySeat && this.mySeat.status !== 'Out'; }

  // True when a round is already running (someone dealt in) but this seat wasn't —
  // they declined or didn't respond to the last start-round vote, so they're sitting
  // out this hand only and will be asked again for the next one.
  get sittingOutThisRound(): boolean {
    if (!this.mySeat || this.mySeat.status !== 'Waiting') return false;
    return !['None', 'Complete', 'Waiting'].includes(this.phase);
  }

  // What the server says this player may do right now, or null when it isn't their turn.
  // Every legality check and amount below comes from here — never recomputed client-side.
  get myOptions(): LegalActionsDto | null {
    const state = this.tableState;
    if (!state || state.currentActorId !== this.myPlayerId) return null;
    return state.currentActorOptions;
  }

  // True only when it is this player's turn and the server offers them at least one action.
  get canAct(): boolean {
    const o = this.myOptions;
    return !!o && (o.canBlind || o.canEndBlind || o.canFold || o.canCall || o.canRaise || o.canDeclareLight);
  }

  get shouldShowBlindBet(): boolean { return this.phase === 'BlindBet' && this.canAct; }

  // Used for turn message and timer.
  get isMyTurn(): boolean { return this.canAct; }

  get currentActorName(): string {
    const actorId = this.tableState?.currentActorId;
    if (!actorId) return '';
    return this.tableState?.seats.find(s => s.playerId === actorId)?.displayName ?? '';
  }

  // One stepper press is one entry fee of the table.
  get amountStep(): number { return this.tableState?.anteAmount || 1; }

  get minBlindAmount(): number { return this.myOptions?.minBlind ?? 0; }
  get maxBlindAmount(): number { return this.myOptions?.maxBlind ?? 0; }
  get callAmount():     number { return this.myOptions?.callAmount ?? 0; }
  get minRaiseAmount(): number { return this.myOptions?.minRaise ?? 0; }
  get maxRaiseAmount(): number { return this.myOptions?.maxRaise ?? 0; }

  // Светло is offered only when the player cannot afford the call.
  get canLight(): boolean { return this.myOptions?.canDeclareLight ?? false; }

  // The seat that declared Светло in the current LightBet phase.
  get lightSeat(): SeatDto | undefined {
    return this.tableState?.seats.find(s => s.status === 'Light');
  }

  get isTied(): boolean {
    return !!this.tableState?.svarkaWinnerIds?.includes(this.myPlayerId);
  }

  get canAffordSvarkaJoin(): boolean {
    if (!this.svarkaJoinWindow) return false;
    return (this.mySeat?.chips ?? 0) >= this.svarkaJoinWindow.entryFee;
  }

  get svarkaEntryFee(): number {
    const s = this.tableState;
    if (!s?.svarkaWinnerIds?.length) return 0;
    // Matches Pot.SvarkaCost server-side: rounded DOWN, in the joining player's favor.
    return Math.floor((s.pot / s.svarkaWinnerIds.length) * 100) / 100;
  }

  // Whether any seated player other than the tied ones could still be invited to buy in —
  // mirrors the server's own eligibility filter (not tied, not Out). When there's no one
  // else at the table, there's nothing to wait for and the tied player can continue at once.
  get hasSvarkaJoinCandidates(): boolean {
    const tiedIds = new Set(this.tableState?.svarkaWinnerIds ?? []);
    return (this.tableState?.seats ?? []).some(
      s => !tiedIds.has(s.playerId) && s.status !== 'Out');
  }

  get seatedCount(): number {
    return this.tableState?.seats.length ?? 0;
  }

  // True once enough seated, funded players exist for a new round — kept separate from
  // canStartRound below so the HUD can tell "not enough players" apart from "still in the
  // post-round cooldown" and show the right hint for each.
  get meetsStartRequirements(): boolean {
    if (!this.seated) return false;
    if (this.phase !== 'None' && this.phase !== 'Complete' && this.phase !== 'Waiting') return false;
    // BUG-4: at least 2 seated players must have enough chips to cover the ante
    const ante = this.tableState?.anteAmount ?? 0;
    const fundedCount = this.tableState?.seats.filter(s => (s.chips ?? 0) >= ante).length ?? 0;
    return this.seatedCount >= 2 && fundedCount >= 2;
  }

  get canStartRound(): boolean {
    if (!this.meetsStartRequirements) return false;
    if (this.phase === 'Complete' && (this.resultBannerShowing || this.roundCompleteReadyIn > 0)) return false;
    return true;
  }

  // ── Lifecycle ─────────────────────────────────────────────────────────────────

  ngOnChanges(): void {
    const myTurn    = this.isMyTurn;
    const currPhase = this.phase;
    // A fresh decision starts not only when it becomes my turn, but also when the phase
    // changes while it's still my turn — e.g. I let BlindBet's countdown run out, the round
    // auto-advances me straight into NormalBet as the same actor (isMyTurn never dips to
    // false in between), but that's a brand new decision and deserves its own countdown,
    // not the exhausted one carried over from the BlindBet step.
    const isNewDecision = myTurn && (!this._prevIsMyTurn || currPhase !== this._prevPhase);
    // Any input change lands here (isActing, the Svarka countdown ticking, another seat's
    // update), so the suggested amounts are set once per decision; after that the player's
    // own amount stands, only pulled back inside the server's range if that range moves.
    if (isNewDecision) {
      this.setDefaultAmounts();
      this._startTimer();
      this._sound.play('turn');
    } else {
      this.keepAmountsInRange();
      if (!myTurn && this._prevIsMyTurn) this._stopTimer();
    }
    this._prevIsMyTurn = myTurn;

    if (currPhase === 'Svarka' && this._prevPhase !== 'Svarka' && this.isTied) {
      this._startSvarkaReadyTimer(this.hasSvarkaJoinCandidates ? SVARKA_JOIN_TIMEOUT_SECONDS : 0);
    } else if (currPhase !== 'Svarka') {
      this._stopSvarkaReadyTimer();
    }

    if (currPhase === 'Complete') {
      // Wait for the parent's result banner to go away before starting the countdown —
      // otherwise the 10s would run concurrently with the banner instead of after it.
      if (!this.resultBannerShowing && !this._roundCompleteTimerStarted) {
        this._roundCompleteTimerStarted = true;
        this._startRoundCompleteTimer();
      }
    } else {
      this._roundCompleteTimerStarted = false;
      this._stopRoundCompleteTimer();
    }
    this._prevPhase = currPhase;
  }

  ngOnDestroy(): void {
    this._stopTimer();
    this._stopSvarkaReadyTimer();
    this._stopRoundCompleteTimer();
  }

  private _startTimer(): void {
    this._stopTimer();
    this.countdown = 30;
    this._timerHandle = setInterval(() => {
      this.countdown--;
      this._cdr.markForCheck();
      if (this.countdown <= 0) {
        this._stopTimer();
        this._autoAct();
      } else if (this.countdown <= TICKING_SECONDS) {
        this._sound.play('tick');
      }
    }, 1000);
  }

  private _stopTimer(): void {
    if (this._timerHandle !== null) {
      clearInterval(this._timerHandle);
      this._timerHandle = null;
    }
    this.countdown = 0;
  }

  private _startSvarkaReadyTimer(seconds: number): void {
    this._stopSvarkaReadyTimer();
    this.svarkaReadyIn = seconds;
    this._svarkaReadyHandle = setInterval(() => {
      this.svarkaReadyIn = Math.max(0, this.svarkaReadyIn - 1);
      this._cdr.markForCheck();
      if (this.svarkaReadyIn <= 0) this._stopSvarkaReadyTimer();
    }, 1000);
  }

  private _stopSvarkaReadyTimer(): void {
    if (this._svarkaReadyHandle !== null) {
      clearInterval(this._svarkaReadyHandle);
      this._svarkaReadyHandle = null;
    }
    this.svarkaReadyIn = 0;
  }

  private _startRoundCompleteTimer(): void {
    this._stopRoundCompleteTimer();
    this.roundCompleteReadyIn = ROUND_COMPLETE_DELAY_SECONDS;
    this._roundCompleteHandle = setInterval(() => {
      this.roundCompleteReadyIn = Math.max(0, this.roundCompleteReadyIn - 1);
      this._cdr.markForCheck();
      if (this.roundCompleteReadyIn <= 0) this._stopRoundCompleteTimer();
    }, 1000);
  }

  private _stopRoundCompleteTimer(): void {
    if (this._roundCompleteHandle !== null) {
      clearInterval(this._roundCompleteHandle);
      this._roundCompleteHandle = null;
    }
    this.roundCompleteReadyIn = 0;
  }

  private _autoAct(): void {
    if (this.phase === 'BlindBet') {
      this.skipBlind.emit();
    } else {
      this.fold.emit();
    }
  }

  // ── Handlers ──────────────────────────────────────────────────────────────────

  onStartRound(): void         { this.startRound.emit(); }
  onRequestStartRound(): void  { this.requestStartRound.emit(); }

  onBlindBet(): void {
    if (this.blindAmount > 0) this.blindBet.emit(this.blindAmount);
  }

  onSkipBlind(): void { this.skipBlind.emit(); }
  onFold():     void  { this.fold.emit(); }
  onLight():    void  { this.light.emit(); }
  onShowdown(): void  { this.showdown.emit(); }

  onCall(): void { this.call.emit(this.callAmount); }

  onRaise(): void {
    if (this.raiseAmount > 0) this.raise.emit(this.raiseAmount);
  }

  onContinueSvarka(): void {
    this.continueSvarka.emit([]);
  }

  setDefaultAmounts(): void {
    if (!this.tableState) return;
    const ante = this.tableState.anteAmount;
    this.blindAmount = this.minBlindAmount;
    // Suggest double the call (or double the ante), kept inside the server's accepted range.
    const suggested = this.callAmount > 0 ? this.callAmount * 2 : ante * 2;
    this.raiseAmount = Math.min(Math.max(suggested, this.minRaiseAmount), this.maxRaiseAmount);
  }

  private keepAmountsInRange(): void {
    if (!this.myOptions) return;
    this.blindAmount = Math.min(Math.max(this.blindAmount, this.minBlindAmount), this.maxBlindAmount);
    this.raiseAmount = Math.min(Math.max(this.raiseAmount, this.minRaiseAmount), this.maxRaiseAmount);
  }
}

import {
  Component, ElementRef, ViewChild, Input,
  OnInit, AfterViewInit, OnDestroy,
  inject, signal, computed, effect, DestroyRef,
} from '@angular/core';
import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { GameHubService } from '../services/game-hub.service';
import { KibikStateService } from '../services/kibik-state.service';
import { PlayerCardService } from '../services/player-card.service';
import { StreakService } from '../services/streak.service';
import { ToastService } from '../shared/services/toast.service';
import { ScreenWakeLockService } from '../shared/services/screen-wake-lock.service';
import { SoundService } from '../shared/services/sound.service';
import { TableStateDto, CardDto, RoundResultDto, StartRoundRequestedDto, StartVoteUpdatedDto, SvetloEliminatedDto, SvetloSvarkaDto, RevealedHandDto, RoundHistoryEntryDto } from '../shared/models/game-state.model';
import { ThreeSevensVariant, CardRevealPolicy } from '../shared/models/table.model';
import { TableRenderer, RenderState } from './table-renderer';
import { BettingHudComponent } from './betting-hud';
import { isChechak, isRedSuit, rankLabel, suitSymbol } from './card-labels';
import { ShownHand, ShownHandsComponent } from './shown-hands/shown-hands';
import { TableChatPanelComponent } from '../chat/table-chat-panel/table-chat-panel';
import { RoundHistoryComponent, RoundHistoryEntry, comboLabel } from './round-history/round-history';
import { TableDiscoverPanelComponent } from './table-discover-panel/table-discover-panel';
import { SeatStatsPanelComponent, SeatStatsPanelData } from './seat-stats-panel/seat-stats-panel';
import { SceneBackgroundComponent } from '../shared/components/scene-background/scene-background';
import { SoundToggleComponent } from '../shared/components/sound-toggle/sound-toggle';
import { InviteFriendsDropdownComponent } from './invite-friends-dropdown/invite-friends-dropdown';
import { KibikApprovalPopupComponent } from '../shared/components/kibik-approval-popup/kibik-approval-popup';
import { EntryModeModalComponent } from '../shared/components/entry-mode-modal/entry-mode-modal';
import { friendlyHubError } from '../shared/utils/error.util';
import { MobileSheetComponent } from '../shared/components/mobile-sheet/mobile-sheet';
import { ViewportService } from '../shared/services/viewport.service';
import { GlobalChatPanelService } from '../shared/services/global-chat-panel.service';
import { TableRulesSummaryComponent } from './table-rules-summary/table-rules-summary';
import { SeatLayout } from './layout/seat-layout';
import { EllipseSeatLayout } from './layout/ellipse-seat-layout';
import { PortraitSeatLayout } from './layout/portrait-seat-layout';

// Stateless, so every table shares one of each.
const ELLIPSE_LAYOUT  = new EllipseSeatLayout();
const PORTRAIT_LAYOUT = new PortraitSeatLayout();

// Seconds past the vote's 0s: when to ask the server again, and when to stop waiting for it.
const START_VOTE_RETRY_AFTER_SECONDS   = 2;
const START_VOTE_GIVE_UP_AFTER_SECONDS = 5;

@Component({
  selector: 'app-game-table',
  imports:  [DecimalPipe, NgTemplateOutlet, FormsModule, BettingHudComponent, TableChatPanelComponent, RoundHistoryComponent, TableDiscoverPanelComponent, SeatStatsPanelComponent, InviteFriendsDropdownComponent, KibikApprovalPopupComponent, EntryModeModalComponent, TableRulesSummaryComponent, MobileSheetComponent, ShownHandsComponent, SceneBackgroundComponent, SoundToggleComponent],
  templateUrl: './game-table.html',
  styleUrl:    './game-table.scss',
})
export class GameTableComponent implements OnInit, AfterViewInit, OnDestroy {
  @ViewChild('gameCanvas') canvasRef!: ElementRef<HTMLCanvasElement>;

  @Input() isObserving = false;
  @Input() kibikTableId: string | null = null;

  private readonly route      = inject(ActivatedRoute);
  private readonly router     = inject(Router);
  readonly auth               = inject(AuthService);
  readonly hub                = inject(GameHubService);
  private readonly kibikState = inject(KibikStateService);
  private readonly playerCard = inject(PlayerCardService);
  private readonly streak     = inject(StreakService);
  private readonly toast      = inject(ToastService);
  private readonly viewport   = inject(ViewportService);
  private readonly globalChat = inject(GlobalChatPanelService);
  private readonly sound      = inject(SoundService);

  tableId = '';

  readonly tableState   = signal<TableStateDto | null>(null);
  readonly myCards      = signal<CardDto[]>([]);
  readonly loading      = signal(true);
  readonly connError    = signal<string | null>(null);
  readonly graphicsFailed = signal(false);
  readonly isActing     = signal(false);
  readonly hubConnected = this.hub.connected;
  readonly roundResult         = signal<RoundResultDto | null>(null);
  readonly startVoteRequest    = signal<StartRoundRequestedDto | null>(null);
  readonly startVoteCancelled  = signal<string | null>(null);
  readonly startVoteStatus     = signal<StartVoteUpdatedDto | null>(null);
  readonly svetloAnnouncement  = signal<{ text: string; isGold: boolean } | null>(null);
  readonly startVoteCountdown  = signal(30);
  private _startVoteTimerHandle: ReturnType<typeof setInterval> | null = null;
  private _startVoteFinalized  = false;

  // Voters shown in the start-round vote popup: display name + yes/no/pending, derived
  // from the live tableState (for names/chips) joined with the latest vote status.
  readonly startVoteVoters = computed(() => {
    const status = this.startVoteStatus();
    const state  = this.tableState();
    if (!status || !state) return [];
    return status.voters.map(v => ({
      playerId:    v.playerId,
      vote:        v.vote,
      displayName: state.seats.find(s => s.playerId === v.playerId)?.displayName ?? '?',
    }));
  });

  // Whether the current player still needs to click Да/Не — the requester and anyone
  // who already responded just see the live status instead of the buttons again.
  readonly hasRespondedToStartVote = computed(() => {
    const myId = this.auth.playerId();
    const req  = this.startVoteRequest();
    if (!myId || !req) return true;
    if (req.requesterId === myId) return true;
    const mine = this.startVoteVoters().find(v => v.playerId === myId);
    return mine ? mine.vote !== null : false;
  });

  // Svarka join window — shown to non-tied players so they can opt in before the tied player continues
  readonly svarkaJoinWindow = signal<{ entryFee: number; timeoutSeconds: number } | null>(null);
  readonly svarkaJoinCountdown = signal(0);
  private _svarkaJoinTimerHandle: ReturnType<typeof setInterval> | null = null;

  readonly revealChoice = computed(() => this.hub.revealChoiceRequired());
  readonly secondsLeft  = signal(0);
  private readonly _revealTimerEffect = effect((onCleanup) => {
    const choice = this.revealChoice();
    if (choice === null) { this.secondsLeft.set(0); return; }
    this.secondsLeft.set(choice.timeoutSeconds);
    const handle = setInterval(() => {
      const next = this.secondsLeft() - 1;
      if (next <= 0) {
        this.hub.revealChoiceRequired.set(null);
      } else {
        this.secondsLeft.set(next);
      }
    }, 1000);
    onCleanup(() => clearInterval(handle));
  });

  readonly handScore = computed(() => scoreHand(this.myCards(), this.tableState()));

  // Everyone else's shown hand, best first, spelled out: on a portrait phone the cards on the
  // table are too small to read (see ShownHandsComponent).
  readonly shownHands = computed<ShownHand[]>(() => {
    const state = this.tableState();
    const myId  = this.auth.playerId();
    if (!state) return [];
    const hands = state.seats
      .filter(s => s.playerId !== myId && s.revealedCards?.length)
      .map(s => ({
        playerId: s.playerId,
        name:     s.displayName,
        cards:    s.revealedCards!,
        score:    scoreHand(s.revealedCards!, state),
      }))
      .sort((a, b) => (b.score ?? 0) - (a.score ?? 0));
    const top = hands[0]?.score ?? null;
    return hands.map(h => ({ ...h, best: top !== null && h.score === top }));
  });

  // ── Derived state ──────────────────────────────────────────────────────────

  // Кибик state
  readonly kibikJoinChips    = signal(100);
  readonly kibikJoinPending  = signal(false);
  readonly kibikPending      = signal(false); // waiting for admin approval to watch

  readonly isObserver = computed(() => {
    if (!this.isObserving) return false;
    const state = this.tableState();
    const myId  = this.auth.playerId();
    return !!state && !!myId && (state.observers ?? []).some(o => o.playerId === myId && o.isApproved);
  });

  readonly hasFreeSeats = computed(() => {
    const state = this.tableState();
    if (!state) return false;
    return state.seats.length < state.maxPlayers;
  });

  readonly isSeated = computed(() => {
    const state = this.tableState();
    const myId  = this.auth.playerId();
    return !!state && !!myId && state.seats.some(s => s.playerId === myId);
  });

  readonly isHouseTable = computed(() => this.tableState()?.isHouseTable ?? false);

  readonly isAdmin = computed(() => {
    const state = this.tableState();
    const myId  = this.auth.playerId();
    return !!state && !!myId && state.adminId === myId && !state.isHouseTable;
  });

  readonly canAct = computed(() => {
    const state = this.tableState();
    const myId  = this.auth.playerId();
    if (!state || !myId) return false;
    if (state.phase === 'Complete') return false;
    return state.currentActorId === myId;
  });

  readonly myChips = computed(() => {
    const state = this.tableState();
    const myId  = this.auth.playerId();
    if (!state || !myId) return 0;
    return state.seats.find(s => s.playerId === myId)?.chips ?? 0;
  });

  // ── Entry mode (play vs watch) — null = not yet chosen (modal shows on direct navigation) ──
  readonly entryChoice = signal<'play' | 'watch' | null>(null);

  // ── Join panel state ────────────────────────────────────────────────────────
  joinChips    = 500;
  joinPassword = '';

  readonly autoRejoining = signal(false);
  private _autoRejoinFired = false;
  private _beforeUnloadHandler: (() => void) | null = null;
  // Set to true when kibik transitions to player so ngOnDestroy skips stopWatching
  private _transitionedToPlayer = false;

  // ── Seat context menu (admin only) ────────────────────────────────────────
  readonly contextMenu = signal<{ playerId: string; displayName: string; chips: number; x: number; y: number } | null>(null);
  private _menuHideTimer: ReturnType<typeof setTimeout> | null = null;

  // ── Per-seat numeric stats panel (declutter avatars) ────────────────────────
  readonly seatScreenPositions = signal<Map<number, { x: number; y: number }>>(new Map());

  // One entry per occupied seat, joining live table state with the renderer's latest
  // screen-space seat positions. `defaultOpen` only seeds each panel's initial collapsed
  // state (see SeatStatsPanelComponent) — it is NOT a live "force open" binding, so a
  // manually closed panel stays closed even if this seat later becomes dealer/actor.
  readonly seatStatsPanels = computed<SeatStatsPanelData[]>(() => {
    const state     = this.tableState();
    const positions = this.seatScreenPositions();
    const canvas    = this.canvasRef?.nativeElement;
    if (!state || !canvas) return [];
    const centerX = canvas.clientWidth / 2;
    const myId    = this.auth.playerId();
    const out: SeatStatsPanelData[] = [];
    for (const s of state.seats) {
      const p = positions.get(s.position);
      if (!p) continue;
      out.push({
        position:       s.position,
        playerId:       s.playerId,
        x:              p.x,
        y:              p.y,
        ...this.panelPlacement(p.x, p.y, centerX, canvas.clientHeight / 2),
        chips:          s.chips,
        chipsWagered:   s.chipsWagered,
        isBlind:        s.isBlind,
        blindBetAmount: s.blindBetAmount,
        defaultOpen:    window.innerWidth >= 900 &&
          (s.position === state.dealerPosition || s.playerId === state.currentActorId || s.playerId === myId),
      });
    }
    return out;
  });

  // Where a seat's (i) button and panel go. On the wide table: beside the avatar, opening away
  // from the table's centre so the panel doesn't cover the felt. On a portrait phone the cards
  // and the bet sit right beside the avatar, so the button is a badge on the avatar's corner
  // toward the centre instead, below it for the side columns and above it for the top row, and
  // the panel opens toward the centre (the side columns are at the screen's edges).
  private panelPlacement(seatX: number, seatY: number, centerX: number, centerY: number)
    : Pick<SeatStatsPanelData, 'side' | 'corner'> {
    // A seat exactly at the centre (the local player's) must default to the right, but its x
    // isn't exactly the centre in floating point, so round to the pixel first.
    const leftOfCentre = Math.round(seatX) < Math.round(centerX);
    const atCentre     = Math.round(seatX) === Math.round(centerX);
    if (!this.portrait() || atCentre) return { side: leftOfCentre ? 'left' : 'right', corner: null };
    const sideColumn = Math.abs(seatX - centerX) > centerX / 2;
    return {
      side:   leftOfCentre ? 'right' : 'left',
      corner: sideColumn || seatY > centerY ? 'lower' : 'upper',
    };
  }

  // ── Admin settings panel state ─────────────────────────────────────────────
  readonly showAdminPanel = signal(false);
  adminAnteAmount         = 10;
  adminTwoSevens          = true;
  adminMaxBlindCircles    = 2;
  adminMaxPlayers         = 9;
  adminMaxBuyIn: number | null = null;
  adminThreeSevens: ThreeSevensVariant = 'SevensBeat';
  adminCardRevealPolicy: CardRevealPolicy = 'AutoReveal';

  readonly historyEntries = computed(() =>
    (this.tableState()?.roundHistory ?? []).map((e: RoundHistoryEntryDto) => ({
      roundIndex:  e.roundIndex,
      winnerName:  e.winnerName,
      combination: comboLabel(e.combination),
      score:       e.score,
      pot:         e.pot,
    }))
  );

  private renderer: TableRenderer | null = null;
  private subs: Subscription[] = [];

  constructor() {
    // The screen stays on while a table is open: a phone dimming mid-hand costs the player a turn.
    inject(ScreenWakeLockService).holdUntilDestroyed(inject(DestroyRef));
  }
  private readonly _knownPlayerNames = new Map<string, string>();
  private _disconnectedPlayerIds = new Set<string>();

  // Freeze canvas updates between win animation and "Нов кръг" click
  private _pendingRender = false;
  private _pendingState: RenderState | null = null;

  // Svetlo card-reveal sequence — queues result events until animation completes
  private _svetloRevealActive  = false;
  private _svetloRevealRunning = false;
  private _pendingSvetloStateDto:   TableStateDto   | null = null;
  private _pendingSvetloState:      RenderState     | null = null;
  private _pendingSvetloResult:     RoundResultDto  | null = null;
  private _svetloAutoFlushTimer:    ReturnType<typeof setTimeout> | null = null;
  private _destroyed = false;
  private _svarkaDomTimers: ReturnType<typeof setTimeout>[] = [];

  // A player on a portrait phone gets the portrait table: seats in two columns, the player at
  // the bottom, a one-row bar and a menu (☰) for everything else. Kibik keeps the wide table,
  // whose split-screen cells can be taller than wide even on a desktop, and with it the rotate
  // prompt on a portrait phone.
  readonly portrait         = computed(() => !this.isObserving && this.viewport.isPhonePortrait());
  readonly showRotatePrompt = computed(() => this.isObserving && this.viewport.isPhonePortrait());
  readonly menuOpen         = signal(false);

  private readonly seatLayout = computed<SeatLayout>(() => this.portrait() ? PORTRAIT_LAYOUT : ELLIPSE_LAYOUT);
  // The renderer arrives later (initRenderer sets the layout then); this follows a turned phone.
  // The layout is read first: in `renderer?.setLayout(layout())` a null renderer would skip the
  // read, and the effect would never learn it depends on the layout.
  private readonly _seatLayoutEffect = effect(() => {
    const layout = this.seatLayout();
    this.renderer?.setLayout(layout);
  });

  openGlobalChat(): void {
    this.menuOpen.set(false);
    this.globalChat.show();
  }

  ngOnInit(): void {
    // In kibik (observer) mode the tableId is passed as @Input; otherwise from route
    this.tableId = this.kibikTableId ?? this.route.snapshot.paramMap.get('id') ?? '';

    // Kibik mode: entry choice is already decided; skip rejoin and beforeunload
    if (this.isObserving) {
      this.entryChoice.set('watch');
    } else {
      // Detect page refresh: beforeunload stores chip count; we read and clear it here.
      const rejoinKey = `rejoin:${this.tableId}`;
      const stored = sessionStorage.getItem(rejoinKey);
      if (stored) {
        sessionStorage.removeItem(rejoinKey);
        try { this.joinChips = JSON.parse(stored).chips; } catch { /* use default */ }
        this.autoRejoining.set(true);
        this.entryChoice.set('play');
      }
      this._beforeUnloadHandler = () => {
        if (this.isSeated()) {
          sessionStorage.setItem(rejoinKey, JSON.stringify({ chips: this.myChips() }));
        }
      };
      window.addEventListener('beforeunload', this._beforeUnloadHandler);
    }

    this.subs.push(
      this.hub.tableUpdated$.subscribe(state => {
        if (state.tableId !== this.tableId) return;
        state.seats.forEach(s => this._knownPlayerNames.set(s.playerId, s.displayName));
        this._announceNewDisconnects(state);
        const rs = this.toRenderState(state);

        if (state.phase === 'LightBet' && !this._svetloRevealActive) {
          // Intermediate Svetlo broadcast — render to show revealed cards,
          // but do NOT update tableState signal (keeps HUD stable) and do NOT
          // affect the _pendingRender freeze (override it if needed).
          this._pendingRender = false;
          this._pendingState  = null;
          this.renderer?.update(rs);
          this._svetloRevealActive  = true;
          this._svetloRevealRunning = false;
          this._pendingSvetloStateDto  = null;
          this._pendingSvetloState     = null;
          this._pendingSvetloResult    = null;
          this._clearSvetloAutoFlush();
          return;
        }

        if (this._svetloRevealActive) {
          // Queue — applied after reveal sequence completes.
          this._pendingSvetloState    = rs;
          this._pendingSvetloStateDto = state;
          return;
        }

        // ── Normal path ──────────────────────────────────────────────────────
        this.tableState.set(state);

        // myCards is only populated by the "HandDealt" push (sent once per round to
        // players actually dealt into it). A 0-chip player sits out every round from
        // here on and never receives that push again, so without this their hand from
        // the last round they played stays cached and keeps showing forever. The
        // server is authoritative on hasHand, so mirror it here.
        const mySeat = state.seats.find(s => s.playerId === this.auth.playerId());
        if (mySeat && !mySeat.hasHand && this.myCards().length > 0) {
          this.myCards.set([]);
        }

        if (this._pendingRender) {
          this._pendingState = rs;
        } else {
          this.renderer?.update(rs);
        }
        if (this.showAdminPanel()) this.syncAdminForm(state);
        if (this.startVoteRequest() &&
            state.phase !== 'None' && state.phase !== 'Complete' && state.phase !== 'Waiting') {
          this._closeStartVote();
        }
        if (this.svarkaJoinWindow() !== null && state.phase !== 'Svarka') {
          this._clearSvarkaJoinTimer();
          this.svarkaJoinWindow.set(null);
        }
        if (!this.isObserving && this.autoRejoining()) {
          if (this.isSeated()) {
            this.autoRejoining.set(false);
          } else if (!this._autoRejoinFired) {
            this._autoRejoinFired = true;
            this.onJoinTable();
            setTimeout(() => this.autoRejoining.set(false), 3000);
          }
        }
      }),
      this.hub.handDealt$.subscribe(cards => {
        this.myCards.set(cards);
      }),
      this.hub.tableDeleted$.subscribe(id => {
        if (id === this.tableId) this.router.navigate(['/lobby']);
      }),
      this.hub.roundResult$.subscribe(result => {
        if (result.tableId && result.tableId !== this.tableId) return;
        if (this._svetloRevealActive) {
          this._pendingSvetloResult = result;
          // Fallback: if SvetloEliminated/Svarka never fires (SvetloWins case),
          // flush automatically after the reveal window.
          if (!this._svetloRevealRunning) {
            this._svetloAutoFlushTimer = setTimeout(() => this._runSvetloReveal([], false), 2200);
          }
          return;
        }
        this._applyRoundResult(result);
      }),
      this.hub.startRoundRequested$.subscribe(dto => {
        if (dto.tableId && dto.tableId !== this.tableId) return;
        if (this.isObserving) return;
        this._clearStartVoteTimer();
        this._startVoteFinalized = false;
        this.startVoteCancelled.set(null);
        this.startVoteRequest.set(dto);
        this.startVoteStatus.set(null);
        this.startVoteCountdown.set(dto.timeoutSeconds ?? 30);
        this._startVoteTimer();
      }),
      this.hub.startVoteUpdated$.subscribe(dto => {
        if (dto.tableId && dto.tableId !== this.tableId) return;
        if (this.isObserving || !this.startVoteRequest()) return;
        this.startVoteStatus.set(dto);
        this.startVoteCountdown.set(dto.remainingSeconds);
      }),
      this.hub.startRoundCancelled$.subscribe(dto => {
        if (dto.tableId && dto.tableId !== this.tableId) return;
        if (this.isObserving) return;
        this._closeStartVote();
        this.startVoteCancelled.set(dto.voterName ? `${dto.voterName} отказа началото на кръга` : (dto.reason ?? 'Кръгът не започна: не достатъчно играчи казаха Да.'));
        setTimeout(() => this.startVoteCancelled.set(null), 3500);
      }),
      this.hub.playerKicked$.subscribe(id => {
        if (id !== this.tableId) return;
        this.connError.set('Изгонен си от масата от администратора.');
        setTimeout(() => this.router.navigate(['/lobby']), 3000);
      }),
      this.hub.playerBanned$.subscribe(id => {
        if (id !== this.tableId) return;
        this.connError.set('Забранен си от тази маса от администратора.');
        setTimeout(() => this.router.navigate(['/lobby']), 3000);
      }),
      this.hub.removedAsAbandoned$.subscribe(id => {
        if (id !== this.tableId) return;
        this.connError.set('Премахнат си от масата, защото не отговори на няколко покани за игра.');
        setTimeout(() => this.router.navigate(['/lobby']), 3000);
      }),
      this.hub.svetloEliminated$.subscribe((dto: SvetloEliminatedDto) => {
        if (dto.tableId && dto.tableId !== this.tableId) return;
        const count = dto.continuingPlayerIds.length;
        const text  = count === 1
          ? 'Светло губи — играчът победи!'
          : `Светло губи — ${count} играчи продължават`;
        this.svetloAnnouncement.set({ text, isGold: false });
        setTimeout(() => this.svetloAnnouncement.set(null), 3000);

        if (this._svetloRevealActive && !this._svetloRevealRunning) {
          this._clearSvetloAutoFlush();
          // For SingleWinner: reveal Svetlo + winner. For NormalContinue: Svetlo only.
          const isFinal = count === 1;
          this._runSvetloReveal(dto.revealedHands ?? [], isFinal);
        }
      }),
      this.hub.svetloSvarka$.subscribe((dto: SvetloSvarkaDto) => {
        if (dto.tableId && dto.tableId !== this.tableId) return;
        const text = `Сварка! Вход: ${dto.entryFee} ст. — следващата ръка е Светло`;
        this.svetloAnnouncement.set({ text, isGold: true });
        setTimeout(() => this.svetloAnnouncement.set(null), 3500);

        if (this._svetloRevealActive && !this._svetloRevealRunning) {
          this._clearSvetloAutoFlush();
          this._runSvetloReveal(dto.revealedHands ?? [], true);
        }
      }),
      // Sent when the grace period has run out and the seat is released (the start of the
      // grace period is announced from the seat's status, see _announceNewDisconnects).
      this.hub.playerDisconnected$.subscribe(({ tableId, playerId }) => {
        if (tableId !== this.tableId) return;
        const name = this._knownPlayerNames.get(playerId) ?? 'Играч';
        this.toast.info(`${name} не се върна навреме и напусна масата.`);
      }),
      this.hub.svarkaJoinWindow$.subscribe(payload => {
        if (payload.tableId && payload.tableId !== this.tableId) return;
        this._clearSvarkaJoinTimer();
        this.svarkaJoinWindow.set(payload);
        this.svarkaJoinCountdown.set(payload.timeoutSeconds);
        this._svarkaJoinTimerHandle = setInterval(() => {
          const next = this.svarkaJoinCountdown() - 1;
          if (next <= 0) {
            this._clearSvarkaJoinTimer();
            this.svarkaJoinWindow.set(null);
          } else {
            this.svarkaJoinCountdown.set(next);
          }
        }, 1000);
      }),
      this.hub.kibikApproved$.subscribe(({ tableId }) => {
        if (tableId !== this.tableId) return;
        this.kibikPending.set(false);
      }),
      this.hub.kibikDenied$.subscribe(({ tableId }) => {
        if (tableId !== this.tableId) return;
        this.kibikPending.set(false);
        this.toast.error('Администраторът отказа достъпа ти като кибик.');
        if (this.isObserving) this.kibikState.removeTable(tableId);
      }),
      this.hub.kibikPending$.subscribe(({ tableId }) => {
        if (tableId !== this.tableId) return;
        this.kibikPending.set(true);
      }),
      this.hub.kibikJoinApproved$.subscribe(({ tableId }) => {
        if (tableId !== this.tableId) return;
        this.kibikJoinPending.set(false);
        this._transitionedToPlayer = true; // prevent stopWatching in ngOnDestroy
        this.kibikState.switchToPlay(tableId);
      }),
      this.hub.kibikJoinDenied$.subscribe(({ tableId }) => {
        if (tableId !== this.tableId) return;
        this.kibikJoinPending.set(false);
        this.toast.error('Администраторът не одобри заявката ти за игра.');
      }),
    );

    this.requestTableState();
  }

  // For kibik: re-join the SignalR group (in case the component was re-created by Angular
  // while the previous instance called stopWatching in ngOnDestroy) and get current state.
  // For normal player: just request the current state.
  private requestTableState(): void {
    if (this.isObserving) {
      this.hub.watchTable(this.tableId).catch(() => {/* table may not allow kibik — ignore */});
    } else {
      this.hub.requestTableState(this.tableId).catch(() => {/* table not found yet — ignore */});
    }
  }

  async ngAfterViewInit(): Promise<void> {
    if (!await this.initRenderer()) this.showGraphicsFailure();
  }

  /**
   * "Опитай отново": a fresh renderer, and a fresh table state for it to draw. Chromium
   * remembers a failed lazy-chunk import for the page's lifetime, so when the renderer chunk
   * itself never arrived only a page reload fetches it again — the seat survives that the
   * same way it survives F5 (see the rejoin key set on beforeunload).
   */
  async retryInit(): Promise<void> {
    this.graphicsFailed.set(false);
    if (await this.initRenderer()) {
      this.requestTableState();
    } else if (navigator.onLine) {
      window.location.reload();
    } else {
      this.showGraphicsFailure();
    }
  }

  private showGraphicsFailure(): void {
    this.graphicsFailed.set(true);
    this.loading.set(false);
  }

  /**
   * The PixiJS renderer is a lazy chunk, so a network drop while the table opens makes init
   * fail — or hang until the browser gives up on the request. Either way this settles within
   * RENDERER_INIT_TIMEOUT_MS, so the player never faces an endless spinner. Returns whether the
   * table is drawn; on failure the loading overlay stays up for the caller to replace.
   */
  private async initRenderer(): Promise<boolean> {
    const renderer = new TableRenderer();
    this.renderer  = renderer;
    this.loading.set(true);
    const init = renderer.init(this.canvasRef.nativeElement);
    try {
      await withTimeout(init, RENDERER_INIT_TIMEOUT_MS);
    } catch {
      // A timed-out init can still finish later; its Application must not stay on the canvas.
      init.then(() => renderer.destroy(), () => {});
      this.renderer = null;
      return false;
    }
    if (this._destroyed) {
      renderer.destroy();
      return true;
    }
    this.wireRenderer(renderer);
    renderer.setLayout(this.seatLayout());
    this.loading.set(false);
    // Render current state if already available (e.g. if tableUpdated$ fired before canvas ready)
    const state = this.tableState();
    if (state) renderer.update(this.toRenderState(state));
    return true;
  }

  private wireRenderer(renderer: TableRenderer): void {
    renderer.onSeatEnter = (position, clientX, clientY) => {
      if (this._menuHideTimer !== null) { clearTimeout(this._menuHideTimer); this._menuHideTimer = null; }
      if (!this.isAdmin()) return;
      const state = this.tableState();
      const myId  = this.auth.playerId();
      const seat  = state?.seats.find(s => s.position === position);
      if (!seat || seat.playerId === myId) return;
      this.contextMenu.set({ playerId: seat.playerId, displayName: seat.displayName, chips: seat.chips, x: clientX, y: clientY });
    };
    renderer.onSeatLeave = () => {
      this._menuHideTimer = setTimeout(() => { this.contextMenu.set(null); this._menuHideTimer = null; }, 150);
    };
    renderer.onSeatClick = (position, clientX, clientY) => {
      const state = this.tableState();
      const myId  = this.auth.playerId();
      const seat  = state?.seats.find(s => s.position === position);
      if (!seat || seat.playerId === myId) return;
      this.playerCard.open(seat.playerId, clientX, clientY);
    };
    // Several kibik tables side by side would talk over each other, so those stay quiet.
    renderer.onSound = (cue, delay, pan) => {
      if (!this.kibikTableId) this.sound.play(cue, { delay, pan });
    };
    renderer.onSeatPositions = (positions) => {
      this.seatScreenPositions.set(new Map(positions.map(p => [p.position, { x: p.x, y: p.y }])));
    };
  }

  ngOnDestroy(): void {
    this._destroyed = true;
    this._svarkaDomTimers.forEach(clearTimeout);
    this._svarkaDomTimers = [];
    this._clearSvetloAutoFlush();
    this._clearSvarkaJoinTimer();
    for (const sub of this.subs) sub.unsubscribe();
    if (this._menuHideTimer !== null) clearTimeout(this._menuHideTimer);
    this._clearStartVoteTimer();
    this.renderer?.destroy();
    if (this._beforeUnloadHandler) {
      window.removeEventListener('beforeunload', this._beforeUnloadHandler);
      this._beforeUnloadHandler = null;
    }
    if (this.isObserving) {
      if (this.tableId && !this._transitionedToPlayer) {
        // Only stop watching if the table was actually removed from the kibik list.
        // Angular's @for may recreate this component while the user is still observing
        // the same table (new instance's ngOnInit calls watchTable first, then this
        // ngOnDestroy fires and would evict the group membership — so we skip it).
        const stillWatched = this.kibikState.watchedTables().some(t => t.tableId === this.tableId);
        if (!stillWatched) {
          this.hub.stopWatching(this.tableId).catch(() => {});
        }
      }
    } else {
      // Skip leaveTable on page refresh — the rejoin key is set by beforeunload.
      // On SPA navigation beforeunload never fires, so we still call it to vacate the seat.
      const isPageRefresh = !!sessionStorage.getItem(`rejoin:${this.tableId}`);
      if (this.tableId && !isPageRefresh) {
        this.hub.leaveTable(this.tableId).catch(() => {});
      }
    }
  }

  // ── Pending render helpers ─────────────────────────────────────────────────

  /** One toast per disconnect, with the time left as the server counts it. */
  private _announceNewDisconnects(state: TableStateDto): void {
    const myId = this.auth.playerId();
    const disconnected = state.seats.filter(s => s.status === 'Disconnected');
    for (const seat of disconnected) {
      if (seat.playerId === myId || this._disconnectedPlayerIds.has(seat.playerId)) continue;
      const seconds = seat.disconnectGraceSecondsRemaining;
      this.toast.info(seconds === null
        ? `${seat.displayName} изгуби връзка.`
        : `${seat.displayName} изгуби връзка. Мястото се пази още ${seconds} сек.`);
    }
    this._disconnectedPlayerIds = new Set(disconnected.map(s => s.playerId));
  }

  private _clearSvarkaJoinTimer(): void {
    if (this._svarkaJoinTimerHandle !== null) {
      clearInterval(this._svarkaJoinTimerHandle);
      this._svarkaJoinTimerHandle = null;
    }
    this.svarkaJoinCountdown.set(0);
  }

  private _flushPendingRender(): void {
    this._pendingRender = false;
    if (this._pendingState) {
      this.renderer?.update(this._pendingState);
      this._pendingState = null;
    }
  }

  // ── Svetlo reveal sequence ──────────────────────────────────────────────────

  private _clearSvetloAutoFlush(): void {
    if (this._svetloAutoFlushTimer !== null) {
      clearTimeout(this._svetloAutoFlushTimer);
      this._svetloAutoFlushTimer = null;
    }
  }

  private _runSvetloReveal(hands: RevealedHandDto[], showOthers: boolean): void {
    this._svetloRevealRunning = true;
    const myId = this.auth.playerId() ?? '';

    const run = async () => {
      // Step 1: Svetlo player's cards are already visible — pause so players can see them.
      await _delay(1200);
      if (this._destroyed) return;

      // Step 2: Reveal other players' hands (staggered), only for final-result scenarios.
      if (showOthers && this.renderer) {
        const state = this._pendingSvetloStateDto ?? this.tableState();
        for (const hand of hands) {
          if (this._destroyed) return;
          const seat  = state?.seats.find(s => s.playerId === hand.playerId);
          if (!seat || !hand.cards?.length) { await _delay(300); continue; }
          const isMe = hand.playerId === myId;
          await this.renderer.revealCardsAtPosition(seat.position, hand.cards, isMe, scoreHand(hand.cards, state));
          await _delay(300);
        }
      }

      // Step 3: Final pause before result.
      await _delay(1000);
      if (this._destroyed) return;

      this._flushSvetloQueue();
    };

    run();
  }

  private _flushSvetloQueue(): void {
    this._svetloRevealActive  = false;
    this._svetloRevealRunning = false;
    this._clearSvetloAutoFlush();

    // Apply queued table state (updates both signal and renderer).
    if (this._pendingSvetloStateDto) {
      this.tableState.set(this._pendingSvetloStateDto);
      this._pendingSvetloStateDto = null;
    }
    // Store as pending so win animation can play over the reveal state before transitioning.
    if (this._pendingSvetloState) {
      this._pendingState     = this._pendingSvetloState;
      this._pendingSvetloState = null;
    }

    if (this._pendingSvetloResult) {
      const result = this._pendingSvetloResult;
      this._pendingSvetloResult = null;
      this._applyRoundResult(result);
    } else {
      this._flushPendingRender();
    }
  }

  private _applyRoundResult(result: RoundResultDto): void {
    this.roundResult.set(result);
    if (!this.isObserving && !this.auth.isGuest()) {
      this.streak.claim();
    }
    this._pendingRender = true;
    setTimeout(() => {
      this.roundResult.set(null);
      this._flushPendingRender();
    }, 4500);

    const state = this.tableState();
    if (state && this.renderer) {
      const myId  = this.auth.playerId() ?? '';
      const myPos = state.seats.find(s => s.playerId === myId)?.position ?? -1;
      const winnerPositions = state.seats
        .filter(s => result.winnerIds.includes(s.playerId))
        .map(s => s.position);

      const isSvarka = result.isSvarka === true;
      if (isSvarka) {
        this.renderer.animateSvarka(winnerPositions);
        this._showSvarkaDomOverlay();
      } else {
        this.renderer.animateWin(winnerPositions, myPos, result.pot);
        if (myPos >= 0 && winnerPositions.includes(myPos) && !this.kibikTableId) this.sound.play('win', { delay: 0.5 });
      }
    }
  }

  private _showSvarkaDomOverlay(): void {
    const parent = this.canvasRef.nativeElement.parentElement;
    if (!parent) return;

    const overlay = document.createElement('div');
    overlay.className = 'svarka-celebration';
    overlay.innerHTML = `
      <div class="svarka-celebration__text">С В А Р К А !</div>
      <img class="svarka-celebration__mascot" src="assets/chechak-mascot.gif" alt="Чечак" />
    `;
    parent.appendChild(overlay);

    const img = overlay.querySelector('img')!;
    img.animate(
      [
        { transform: 'translateX(-120px) translateY(0px)   scaleX(-1)' },
        { transform: 'translateX(-120px) translateY(-70px) scaleX(-1)' },
        { transform: 'translateX(0px)    translateY(-25px) scaleX(1)'  },
        { transform: 'translateX(120px)  translateY(-70px) scaleX(1)'  },
        { transform: 'translateX(120px)  translateY(0px)   scaleX(1)'  },
        { transform: 'translateX(0px)    translateY(-50px) scaleX(-1)' },
      ],
      { duration: 2400, iterations: 1, easing: 'ease-in-out' },
    );

    this._svarkaDomTimers.push(setTimeout(() => {
      overlay.style.transition = 'opacity 0.6s';
      overlay.style.opacity    = '0';
    }, 3800));

    this._svarkaDomTimers.push(setTimeout(() => {
      overlay.remove();
    }, 4450));
  }

  dismissRoundResult(): void {
    this.roundResult.set(null);
    this._flushPendingRender();
  }

  // ── Start-vote popup ───────────────────────────────────────────────────────

  async onRequestStartRound(): Promise<void> {
    this._flushPendingRender();
    await this.safeInvoke(() => this.hub.requestStartRound(this.tableId));
  }

  async onVoteStart(accept: boolean): Promise<void> {
    // Keep the popup open — it now switches to a read-only status view (see
    // hasRespondedToStartVote) so the player can watch who else is still deciding.
    await this.safeInvoke(() => this.hub.voteStartRound(this.tableId, accept));
  }

  private _startVoteTimer(): void {
    let overdueSeconds = 0;
    this._startVoteTimerHandle = setInterval(() => {
      const next = this.startVoteCountdown() - 1;
      this.startVoteCountdown.set(Math.max(0, next));
      if (next > 0 || this.isObserving || !this.startVoteRequest()) return;

      if (!this._startVoteFinalized) {
        // Any connected client may call this once the timeout elapses — the server
        // only acts on the first call and ignores the rest, so this is safe even if
        // several clients' local timers fire within the same second.
        this._startVoteFinalized = true;
        this.hub.finalizeStartRound(this.tableId).catch(() => {});
        return;
      }

      // The local clock can run a second ahead of the server's, which then ignores that
      // first call: ask once more. If the outcome still never arrives (a lost message),
      // close the popup anyway and reload the table, so the player is never stuck at 0s.
      overdueSeconds++;
      if (overdueSeconds === START_VOTE_RETRY_AFTER_SECONDS) {
        this.hub.finalizeStartRound(this.tableId).catch(() => {});
      } else if (overdueSeconds >= START_VOTE_GIVE_UP_AFTER_SECONDS) {
        this._closeStartVote();
        this.hub.requestTableState(this.tableId).catch(() => {});
      }
    }, 1000);
  }

  private _closeStartVote(): void {
    this._clearStartVoteTimer();
    this.startVoteRequest.set(null);
    this.startVoteStatus.set(null);
  }

  private _clearStartVoteTimer(): void {
    if (this._startVoteTimerHandle !== null) {
      clearInterval(this._startVoteTimerHandle);
      this._startVoteTimerHandle = null;
    }
  }

  async leaveTable(): Promise<void> {
    if (this.isSeated()) {
      try {
        await this.hub.leaveTable(this.tableId);
      } catch {
        // navigate regardless — server handles idle timeout
      }
    }
    this.auth.refreshProfile();
    this.router.navigate(['/lobby']);
  }

  async onEntryMode(mode: 'play' | 'watch'): Promise<void> {
    if (mode === 'watch') {
      try {
        await this.hub.watchTable(this.tableId);
        this.kibikState.addTable(this.tableId, this.tableState()?.name ?? '');
        this.router.navigate(['/kibik']);
      } catch (err: unknown) {
        this.toast.error(friendlyHubError(err, 'Грешка при свързване като кибик.'));
      }
    } else {
      this.entryChoice.set('play');
    }
  }

  // ── Join panel ─────────────────────────────────────────────────────────────

  async onJoinTable(): Promise<void> {
    if (this.joinChips > this.auth.chips()) {
      this.connError.set('Нямаш достатъчно стотинки.');
      setTimeout(() => this.connError.set(null), 5000);
      return;
    }
    const state = this.tableState();
    if (state?.maxBuyIn !== null && state?.maxBuyIn !== undefined && this.joinChips > state.maxBuyIn) {
      this.connError.set(`Тази маса позволява максимум ${state.maxBuyIn} стотинки.`);
      setTimeout(() => this.connError.set(null), 5000);
      return;
    }
    await this.safeInvoke(() => this.hub.joinTable(this.tableId, this.joinChips, this.joinPassword || undefined));
  }

  // ── Кибик join-next-hand ───────────────────────────────────────────────────

  async onKibikJoinNextHand(): Promise<void> {
    const chips = this.kibikJoinChips();
    if (chips <= 0) {
      this.toast.error('Въведи валиден брой стотинки.');
      return;
    }
    if (chips > this.auth.chips()) {
      this.toast.error('Нямаш достатъчно стотинки.');
      return;
    }
    this.kibikJoinPending.set(true);
    try {
      await this.hub.requestJoinAsPlayer(this.tableId, chips);
    } catch (err: unknown) {
      this.kibikJoinPending.set(false);
      this.toast.error(friendlyHubError(err, 'Грешка при заявката.'));
    }
  }

  // ── Admin panel ────────────────────────────────────────────────────────────

  openAdminPanel(): void {
    const state = this.tableState();
    if (state) this.syncAdminForm(state);
    this.menuOpen.set(false);
    this.showAdminPanel.set(true);
  }

  closeAdminPanel(): void {
    this.showAdminPanel.set(false);
  }

  async onDeleteTable(): Promise<void> {
    await this.safeInvoke(() => this.hub.deleteTable(this.tableId));
  }

  onMenuEnter(): void {
    if (this._menuHideTimer !== null) { clearTimeout(this._menuHideTimer); this._menuHideTimer = null; }
  }

  onMenuLeave(): void {
    this._menuHideTimer = setTimeout(() => { this.contextMenu.set(null); this._menuHideTimer = null; }, 150);
  }

  async onKickPlayer(targetPlayerId: string): Promise<void> {
    this.contextMenu.set(null);
    await this.safeInvoke(() => this.hub.kickPlayer(this.tableId, targetPlayerId));
  }

  async onBanPlayer(targetPlayerId: string): Promise<void> {
    this.contextMenu.set(null);
    await this.safeInvoke(() => this.hub.banPlayer(this.tableId, targetPlayerId));
  }

  async onSaveSettings(): Promise<void> {
    await this.safeInvoke(() =>
      this.hub.updateTableSettings(this.tableId, {
        threeSevensVariant: this.adminThreeSevens,
        twoSevensEnabled:   this.adminTwoSevens,
        maxBlindCircles:    this.adminMaxBlindCircles,
        maxPlayers:         this.adminMaxPlayers,
        anteAmount:         this.adminAnteAmount,
        maxBuyIn:           this.adminMaxBuyIn,
        cardRevealPolicy:   this.adminCardRevealPolicy,
      }));
    this.showAdminPanel.set(false);
  }

  private syncAdminForm(state: TableStateDto): void {
    this.adminAnteAmount       = state.anteAmount;
    this.adminTwoSevens        = state.twoSevensEnabled;
    this.adminMaxBlindCircles  = state.maxBlindCircles;
    this.adminMaxPlayers       = state.maxPlayers;
    this.adminMaxBuyIn           = state.maxBuyIn;
    this.adminThreeSevens        = state.threeSevensVariant as ThreeSevensVariant;
    this.adminCardRevealPolicy   = state.cardRevealPolicy as CardRevealPolicy;
  }

  // ── Betting action handlers (wired from BettingHudComponent outputs) ──────

  async onStartRound():                       Promise<void> { await this.safeInvoke(() => this.hub.startRound(this.tableId)); }
  async onBlindBet(amount: number):           Promise<void> { await this.safeInvoke(() => this.hub.placeBlindBet(this.tableId, amount)); }
  async onSkipBlind():                        Promise<void> { await this.safeInvoke(() => this.hub.endBlindBetting(this.tableId)); }
  async onFold():                             Promise<void> { await this.safeInvoke(() => this.hub.placeBet(this.tableId, 'Fold', 0)); }
  async onCall(amount: number):               Promise<void> { await this.safeInvoke(() => this.hub.placeBet(this.tableId, 'Call', amount)); }
  async onRaise(amount: number):              Promise<void> { await this.safeInvoke(() => this.hub.placeBet(this.tableId, 'Raise', amount)); }
  async onLight():                            Promise<void> { await this.safeInvoke(() => this.hub.declareLightBet(this.tableId)); }
  async onShowdown():                         Promise<void> { await this.safeInvoke(() => this.hub.callShowdown(this.tableId)); }
  async onContinueSvarka(joining: string[]):  Promise<void> { await this.safeInvoke(() => this.hub.continueSvarka(this.tableId, joining)); }
  async onRegisterSvarkaJoin(join: boolean):  Promise<void> {
    this._clearSvarkaJoinTimer();
    this.svarkaJoinWindow.set(null);
    await this.safeInvoke(() => this.hub.registerSvarkaJoin(this.tableId, join));
  }
  async onRevealNow():                        Promise<void> { await this.hub.chooseRevealCards(this.tableId, true); }
  async onHideCards():                        Promise<void> { await this.hub.chooseRevealCards(this.tableId, false); }

  private async safeInvoke(fn: () => Promise<void>): Promise<void> {
    if (this.isActing()) return;
    this.isActing.set(true);
    try {
      await fn();
    } catch (err: unknown) {
      let msg = 'Грешка при изпращане на действие.';
      if (err instanceof Error) {
        const m = err.message.match(/HubException:\s*(.+)$/s);
        msg = (m ? m[1] : err.message).trim();
      }
      this.connError.set(msg);
      setTimeout(() => this.connError.set(null), 5000);
    } finally {
      this.isActing.set(false);
    }
  }

  // ── Label helpers (used in template) ─────────────────────────────────────

  phaseLabel(phase: string | undefined): string {
    if (!phase) return '';
    const labels: Record<string, string> = {
      None:      'Изчакване на играчи',
      Waiting:   'Изчакване на играчи',
      Ante:      'Вход',
      Dealing:   'Раздаване',
      BlindBet:  'Сляпо залагане',
      NormalBet: 'Залагане',
      LightBet:  'Светло',
      Showdown:  'Сравняване',
      Svarka:    'Сварка!',
      Complete:  'Завършена',
    };
    return labels[phase] ?? phase;
  }

  readonly rankLabel  = rankLabel;
  readonly suitSymbol = suitSymbol;
  readonly isRed      = isRedSuit;
  readonly isChechak  = isChechak;

  // ── DTO → renderer state ──────────────────────────────────────────────────

  private toRenderState(dto: TableStateDto): RenderState {
    const myId = this.auth.playerId() ?? '';
    return {
      phase:          dto.phase,
      pot:            dto.pot,
      dealerPosition: dto.dealerPosition,
      currentActorId: dto.currentActorId,
      myPosition:     dto.seats.find(s => s.playerId === myId)?.position ?? -1,
      seats: dto.seats.map(s => ({
        position:       s.position,
        displayName:    s.displayName,
        avatarUrl:      s.playerId === myId ? (this.auth.avatarUrl()       ?? s.avatarUrl)      : s.avatarUrl,
        avatarOffsetX:  s.playerId === myId ? (this.auth.avatarOffsetX()  ?? s.avatarOffsetX)  : s.avatarOffsetX,
        avatarOffsetY:  s.playerId === myId ? (this.auth.avatarOffsetY()  ?? s.avatarOffsetY)  : s.avatarOffsetY,
        avatarZoom:     s.playerId === myId ? (this.auth.avatarZoom()     ?? s.avatarZoom)     : s.avatarZoom,
        chips:          s.chips,
        chipsWagered:   s.chipsWagered,
        status:         s.status,
        hasHand:        s.hasHand,
        isDealer:       s.position === dto.dealerPosition,
        isMe:           s.playerId === myId,
        isCurrentActor: s.playerId === dto.currentActorId,
        revealedCards:  s.revealedCards,
        revealedScore:  s.revealedCards ? scoreHand(s.revealedCards, dto) : null,
        isBlind:        s.isBlind,
        blindBetAmount: s.blindBetAmount,
        isBot:          s.isBot,
      })),
    };
  }
}

function _delay(ms: number): Promise<void> {
  return new Promise(resolve => setTimeout(resolve, ms));
}

/** Long enough for a slow mobile connection to fetch the renderer chunk. */
const RENDERER_INIT_TIMEOUT_MS = 15_000;

function withTimeout<T>(promise: Promise<T>, ms: number): Promise<T> {
  let handle: ReturnType<typeof setTimeout>;
  const timeout = new Promise<never>((_, reject) => {
    handle = setTimeout(() => reject(new Error(`Timed out after ${ms} ms`)), ms);
  });
  return Promise.race([promise, timeout]).finally(() => clearTimeout(handle));
}

// ── Hand scorer (mirrors backend HandScorer logic) ────────────────────────────

function scoreHand(cards: CardDto[], state: TableStateDto | null): number | null {
  if (cards.length !== 3 || !state) return null;

  const RANK_VALUE: Record<string, number> = {
    Ace: 11, King: 10, Queen: 10, Jack: 10, Ten: 10, Nine: 9, Eight: 8, Seven: 7,
  };
  const val = (rank: string) => RANK_VALUE[rank] ?? 0;

  const chechak  = cards.find(isChechak) ?? null;
  const others   = cards.filter(c => !isChechak(c));
  const ranks    = cards.map(c => c.rank);

  // Chechak + same-rank pair → Three of a Kind (mirrors ChechakFlushEvaluator deferring to
  // ThreeAcesEvaluator / ChechakThreeOfAKindEvaluator in the backend chain).
  // Must run BEFORE the flush and Two-Aces checks so the pair is not mistaken for a flush.
  if (chechak && others.length === 2 && others[0].rank === others[1].rank) {
    const r = others[0].rank;
    if (r === 'Ace') return 33;                                     // A + A + 7♣ = Three Aces
    if (r === 'Seven') {                                            // 7 + 7 + 7♣ = Three Sevens
      if (state.threeSevensVariant === 'SevensBeat') return 34;
      if (state.threeSevensVariant === 'AcesBeat')   return 32.5;
      return 7 + 7 + 11;                                           // Variant C: actual values (25)
    }
    return val(r) * 2 + 11;                                        // e.g. K+K+7♣ = 10+10+11 = 31
  }

  // Three of a kind — all three same rank (Chechak case already handled above)
  if (ranks.every(r => r === ranks[0])) {
    if (ranks[0] === 'Seven') {
      if (state.threeSevensVariant === 'SevensBeat') return 34;
      if (state.threeSevensVariant === 'AcesBeat')   return 32.5;
      return 21;                                                    // Variant C: 7×3 (no Chechak)
    }
    if (ranks[0] === 'Ace') return 33;
    return val(ranks[0]) * 3;
  }

  // Two Aces
  if (ranks.filter(r => r === 'Ace').length === 2) return 22;

  // Two Sevens — Chechak never counts toward this pair (mirrors the backend
  // TwoSevensEvaluator fix): it always acts as a joker instead, even though its rank
  // is also Seven. Three-of-a-kind already handled the all-three-Sevens case above.
  const regularSevensCount = cards.filter(c => c.rank === 'Seven' && !isChechak(c)).length;
  if (state.twoSevensEnabled && regularSevensCount === 2) return 23;

  // Flush — group non-chechak by suit, chechak joins the best group
  const suitSum: Record<string, number> = {};
  for (const c of others) suitSum[c.suit] = (suitSum[c.suit] ?? 0) + val(c.rank);

  let bestFlush = 0;
  if (chechak) {
    // Chechak (worth 11) pairs with any suit group; also valid alone as 2-card flush
    for (const s of Object.keys(suitSum)) bestFlush = Math.max(bestFlush, suitSum[s] + 11);
    // Edge case: two non-chechak cards of different suits → pair chechak with the highest single
    if (others.length === 2 && Object.keys(suitSum).length === 2) {
      for (const c of others) bestFlush = Math.max(bestFlush, val(c.rank) + 11);
    }
    // 3-card flush: two non-chechak same suit + chechak counts above
  } else {
    for (const [, sum] of Object.entries(suitSum)) {
      // Only count if >= 2 cards share the suit
      const count = others.filter(c => suitSum[c.suit] === sum).length;
      if (count >= 2) bestFlush = Math.max(bestFlush, sum);
    }
    // Exact count per suit
    const bySuit: Record<string, CardDto[]> = {};
    for (const c of cards) (bySuit[c.suit] ??= []).push(c);
    bestFlush = 0;
    for (const group of Object.values(bySuit)) {
      if (group.length >= 2) bestFlush = Math.max(bestFlush, group.reduce((s, c) => s + val(c.rank), 0));
    }
  }

  if (bestFlush > 0) return bestFlush;

  // No combination — best single card value (Chechak worth 11)
  return Math.max(...cards.map(c => isChechak(c) ? 11 : val(c.rank)));
}

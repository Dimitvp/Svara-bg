import { Injectable, OnDestroy, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import * as signalR from '@microsoft/signalr';
import { Subject, BehaviorSubject, Subscription } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';
import { CreateTableRequest } from '../shared/models/table.model';
import { UpdateTableSettingsRequest } from '../shared/models/table.model';
import { TableStateDto, CardDto, RoundResultDto, StartRoundRequestedDto, StartRoundCancelledDto, StartVoteUpdatedDto, SvetloEliminatedDto, SvetloSvarkaDto } from '../shared/models/game-state.model';

/** How long the server keeps a dropped player's seat (GameLimits.DisconnectGracePeriodSeconds). */
const SEAT_GRACE_MS = 30_000;

/** Enough for the shutting-down server to credit the table chips back before the balance is re-read. */
const SERVER_RESTART_BALANCE_REFRESH_MS = 3_000;

const RETRY_MS        = 2_000;
const RETRY_JITTER_MS = 500;

/**
 * SignalR's default schedule (0, 2, 10, 30 s) fires its third attempt ~13 s after a drop, so a
 * short outage could come back after the seat was already released. Retry every 2 s while the
 * seat can still be saved, then back off; give up after a minute. The ±500 ms jitter keeps a
 * whole room of players dropped by the same server restart from reconnecting in lockstep.
 */
export const gameHubReconnectPolicy: signalR.IRetryPolicy = {
  nextRetryDelayInMilliseconds: ({ previousRetryCount, elapsedMilliseconds }) => {
    if (previousRetryCount === 0) return 0;
    if (elapsedMilliseconds < SEAT_GRACE_MS)
      return RETRY_MS + Math.round((Math.random() * 2 - 1) * RETRY_JITTER_MS);
    if (elapsedMilliseconds < 60_000) return 10_000;
    return null;
  },
};

@Injectable({ providedIn: 'root' })
export class GameHubService implements OnDestroy {
  private readonly auth   = inject(AuthService);
  private readonly toast  = inject(ToastService);
  private readonly router = inject(Router);

  private connection: signalR.HubConnection | null = null;
  private _stopping = false;
  private readonly _profileRefreshSub: Subscription;

  constructor() {
    this._profileRefreshSub = this.auth.profileRefreshed$.subscribe(() => this.refreshMyAvatar());
  }

  readonly tableUpdated$        = new Subject<TableStateDto>();
  readonly handDealt$           = new Subject<CardDto[]>();
  readonly tableDeleted$        = new Subject<string>();
  readonly roundResult$         = new Subject<RoundResultDto>();
  readonly startRoundRequested$ = new Subject<StartRoundRequestedDto>();
  readonly startRoundCancelled$ = new Subject<StartRoundCancelledDto>();
  readonly startVoteUpdated$    = new Subject<StartVoteUpdatedDto>();
  readonly playerKicked$        = new Subject<string>();
  readonly playerBanned$        = new Subject<string>();
  readonly removedAsAbandoned$  = new Subject<string>();
  readonly svetloEliminated$    = new Subject<SvetloEliminatedDto>();
  readonly svetloSvarka$        = new Subject<SvetloSvarkaDto>();
  readonly playerDisconnected$  = new Subject<{ tableId: string; playerId: string }>();
  readonly publicTablesUpdated$ = new Subject<void>();
  readonly svarkaJoinWindow$    = new Subject<{ tableId?: string; entryFee: number; timeoutSeconds: number }>();
  readonly connected$           = new BehaviorSubject<boolean>(false);
  readonly connected            = signal(false);
  /** The single table this connection is seated (playing) at, or null. The one canonical
   *  place membership is tracked — components must read this instead of keeping their own copy. */
  readonly seatedTableId        = signal<string | null>(null);
  /** Every table this connection is currently watching as a kibik (observer). */
  readonly watchedTableIds      = signal<ReadonlySet<string>>(new Set());
  readonly currentTableState    = signal<TableStateDto | null>(null);
  readonly revealChoiceRequired = signal<{ tableId: string; timeoutSeconds: number; expiresAt: number } | null>(null);

  // Кибик events
  readonly kibikRequested$    = new Subject<{ tableId: string; playerId: string; displayName: string }>();
  readonly kibikApproved$     = new Subject<{ tableId: string }>();
  readonly kibikDenied$       = new Subject<{ tableId: string }>();
  readonly kibikPending$      = new Subject<{ tableId: string }>();
  readonly kibikJoinRequested$ = new Subject<{ tableId: string; playerId: string; displayName: string; avatarUrl: string | null; chips: number; offsetX: number | null; offsetY: number | null; zoom: number | null }>();
  readonly kibikJoinApproved$ = new Subject<{ tableId: string }>();
  readonly kibikJoinDenied$   = new Subject<{ tableId: string }>();
  readonly kibikJoinPending$  = new Subject<{ tableId: string }>();

  async connect(): Promise<void> {
    if (this.connection?.state === signalR.HubConnectionState.Connected) return;

    this._stopping = false;
    this.connection = new signalR.HubConnectionBuilder()
      .withUrl(environment.gameHubUrl, {
        accessTokenFactory: () => this.auth.getToken() ?? '',
      })
      .withAutomaticReconnect(gameHubReconnectPolicy)
      .configureLogging(signalR.LogLevel.None)
      .build();

    this.connection.on('TableUpdated',        (state: TableStateDto)              => { this.tableUpdated$.next(state); this.currentTableState.set(state); });
    this.connection.on('HandDealt',           (cards: CardDto[])                  => this.handDealt$.next(cards));
    this.connection.on('TableDeleted',        (tableId: string)                   => { this.clearMembership(tableId); this.tableDeleted$.next(tableId); });
    this.connection.on('RoundResult',         (result: RoundResultDto)            => this.roundResult$.next(result));
    this.connection.on('StartRoundRequested', (dto: StartRoundRequestedDto)       => this.startRoundRequested$.next(dto));
    this.connection.on('StartRoundCancelled', (dto: StartRoundCancelledDto)       => this.startRoundCancelled$.next(dto));
    this.connection.on('StartVoteUpdated',    (dto: StartVoteUpdatedDto)          => this.startVoteUpdated$.next(dto));
    this.connection.on('PlayerKicked',        (tableId: string)                   => { this.clearMembership(tableId); this.playerKicked$.next(tableId); });
    this.connection.on('PlayerBanned',        (tableId: string)                   => { this.clearMembership(tableId); this.playerBanned$.next(tableId); });
    this.connection.on('RemovedAsAbandoned',  (tableId: string)                   => { this.clearMembership(tableId); this.removedAsAbandoned$.next(tableId); });
    this.connection.on('SvetloEliminated',    (dto: SvetloEliminatedDto)          => this.svetloEliminated$.next(dto));
    this.connection.on('SvetloSvarka',        (dto: SvetloSvarkaDto)              => this.svetloSvarka$.next(dto));
    this.connection.on('PlayerDisconnected',  (p: { tableId: string; playerId: string }) => this.playerDisconnected$.next(p));
    this.connection.on('ServerRestarting',    () => this.onServerRestarting());
    this.connection.on('RevealChoiceRequired', (payload: { tableId: string; timeoutSeconds: number }) =>
      this.revealChoiceRequired.set({ ...payload, expiresAt: Date.now() + payload.timeoutSeconds * 1000 }));
    this.connection.on('RevealChoiceAcknowledged', () => this.revealChoiceRequired.set(null));
    this.connection.on('PublicTablesUpdated', () => this.publicTablesUpdated$.next());
    this.connection.on('SvarkaJoinWindow', (payload: { tableId?: string; entryFee: number; timeoutSeconds: number }) =>
      this.svarkaJoinWindow$.next(payload));

    // Кибик events
    this.connection.on('KibikRequested',    (p: { tableId: string; playerId: string; displayName: string })                                                                                                        => this.kibikRequested$.next(p));
    this.connection.on('KibikApproved',     (p: { tableId: string })                                                                                                                                              => this.kibikApproved$.next(p));
    this.connection.on('KibikDenied',       (p: { tableId: string })                                                                                                                                              => this.kibikDenied$.next(p));
    this.connection.on('KibikPending',      (p: { tableId: string })                                                                                                                                              => this.kibikPending$.next(p));
    this.connection.on('KibikJoinRequested',(p: { tableId: string; playerId: string; displayName: string; avatarUrl: string | null; chips: number; offsetX: number | null; offsetY: number | null; zoom: number | null }) => this.kibikJoinRequested$.next(p));
    this.connection.on('KibikJoinApproved', (p: { tableId: string })                                                                                                                                              => this.kibikJoinApproved$.next(p));
    this.connection.on('KibikJoinDenied',   (p: { tableId: string })                                                                                                                                              => this.kibikJoinDenied$.next(p));
    this.connection.on('KibikJoinPending',  (p: { tableId: string })                                                                                                                                              => this.kibikJoinPending$.next(p));

    this.connection.onreconnecting(() => {
      this.connected$.next(false);
      this.connected.set(false);
      this.toast.error('Изгубена връзка с игровия сървър. Опит за повторно свързване…');
    });

    this.connection.onreconnected(() => {
      this.connected$.next(true);
      this.connected.set(true);
      void this.rejoinAfterReconnect();
    });

    this.connection.onclose(() => {
      this.connected$.next(false);
      this.connected.set(false);
      if (!this._stopping) {
        this.toast.error('Връзката с игровия сървър е прекъсната.');
      }
    });

    await this.connection.start();
    this.connected$.next(true);
    this.connected.set(true);
  }

  async disconnect(): Promise<void> {
    this._stopping = true;
    await this.connection?.stop();
    this.connected$.next(false);
    this.connected.set(false);
  }

  async createTable(request: CreateTableRequest): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('CreateTable', request);
  }

  async joinTable(tableId: string, chips: number, password?: string): Promise<void> {
    await this.ensureConnected();
    const avatarUrl  = this.auth.avatarUrl()     ?? null;
    const offsetX    = this.auth.avatarOffsetX() ?? null;
    const offsetY    = this.auth.avatarOffsetY() ?? null;
    const zoom       = this.auth.avatarZoom()    ?? null;
    if (password) {
      await this.connection!.invoke('JoinTableWithPassword', tableId, chips, password, avatarUrl, offsetX, offsetY, zoom);
    } else {
      await this.connection!.invoke('JoinTable', tableId, chips, avatarUrl, offsetX, offsetY, zoom);
    }
    this.seatedTableId.set(tableId);
  }

  async requestTableState(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('RequestTableState', tableId);
  }

  async leaveTable(tableId: string): Promise<void> {
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('LeaveTable', tableId);
    this.seatedTableId.set(null);
    this.currentTableState.set(null);
  }

  async startRound(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('StartRound', tableId);
  }

  async requestStartRound(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('RequestStartRound', tableId);
  }

  async voteStartRound(tableId: string, accept: boolean): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('VoteStartRound', tableId, accept);
  }

  async finalizeStartRound(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('FinalizeStartRound', tableId);
  }

  async placeBlindBet(tableId: string, amount: number): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('PlaceBlindBet', tableId, amount);
  }

  async endBlindBetting(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('EndBlindBetting', tableId);
  }

  async placeBet(tableId: string, action: string, amount: number): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('PlaceBet', tableId, action, amount);
  }

  async declareLightBet(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('DeclareLightBet', tableId);
  }

  async callShowdown(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('CallShowdown', tableId);
  }

  async chooseRevealCards(tableId: string, reveal: boolean): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('ChooseRevealCards', tableId, reveal);
    this.revealChoiceRequired.set(null);
  }

  async continueSvarka(tableId: string, joiningPlayerIds: string[]): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('ContinueSvarka', tableId, joiningPlayerIds);
  }

  async registerSvarkaJoin(tableId: string, wantsToJoin: boolean): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('RegisterSvarkaJoin', tableId, wantsToJoin);
  }

  async kickPlayer(tableId: string, targetPlayerId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('KickPlayer', tableId, targetPlayerId);
  }

  async banPlayer(tableId: string, targetPlayerId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('BanPlayer', tableId, targetPlayerId);
  }

  async updateTableSettings(tableId: string, request: UpdateTableSettingsRequest): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('UpdateTableSettings', tableId, request);
  }

  async deleteTable(tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('DeleteTable', tableId);
  }

  // ── Кибик methods ─────────────────────────────────────────────────────────

  async watchTable(tableId: string, password?: string): Promise<void> {
    await this.ensureConnected();
    if (password) {
      await this.connection!.invoke('WatchTableWithPassword', tableId, password);
    } else {
      await this.connection!.invoke('WatchTable', tableId);
    }
    this.addWatchedTable(tableId);
  }

  async stopWatching(tableId: string): Promise<void> {
    // Intent to stop is immediate regardless of connection state — a reconnect afterward must
    // not try to re-watch a table the caller explicitly left.
    this.removeWatchedTable(tableId);
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('StopWatching', tableId);
  }

  async approveKibik(tableId: string, playerId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('ApproveKibik', tableId, playerId);
  }

  async denyKibik(tableId: string, playerId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('DenyKibik', tableId, playerId);
  }

  async requestJoinAsPlayer(tableId: string, chips: number): Promise<void> {
    await this.ensureConnected();
    const avatarUrl = this.auth.avatarUrl()     ?? null;
    const offsetX   = this.auth.avatarOffsetX() ?? null;
    const offsetY   = this.auth.avatarOffsetY() ?? null;
    const zoom      = this.auth.avatarZoom()    ?? null;
    await this.connection!.invoke('RequestJoinAsPlayer', tableId, chips, avatarUrl, offsetX, offsetY, zoom);
  }

  async approveKibikJoin(tableId: string, playerId: string, chips: number, avatarUrl: string | null, offsetX: number | null, offsetY: number | null, zoom: number | null): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('ApproveKibikJoin', tableId, playerId, chips, avatarUrl, offsetX, offsetY, zoom);
  }

  async denyKibikJoin(tableId: string, playerId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('DenyKibikJoin', tableId, playerId);
  }

  refreshMyAvatar(): void {
    if (this.connection?.state === signalR.HubConnectionState.Connected) {
      this.connection.invoke(
        'RefreshMyAvatar',
        this.auth.avatarUrl()     ?? null,
        this.auth.avatarOffsetX() ?? null,
        this.auth.avatarOffsetY() ?? null,
        this.auth.avatarZoom()    ?? null,
      ).catch(console.error);
    }
  }

  private async ensureConnected(): Promise<void> {
    if (this.connection?.state !== signalR.HubConnectionState.Connected) {
      await this.connect();
    }
  }

  private addWatchedTable(tableId: string): void {
    this.watchedTableIds.update(ids => new Set(ids).add(tableId));
  }

  private removeWatchedTable(tableId: string): void {
    if (!this.watchedTableIds().has(tableId)) return;
    this.watchedTableIds.update(ids => {
      const next = new Set(ids);
      next.delete(tableId);
      return next;
    });
  }

  /** Clears local membership for a table we've been forced out of (kicked, banned, deleted). */
  /**
   * The Game server is shutting down: it voids the hand in progress, credits this player's table
   * chips back to their balance and drops every table — there is no seat to come back to. The
   * message arrives just before the credit (the last moment the connection is still up), hence
   * the delayed balance refresh.
   */
  private onServerRestarting(): void {
    this.seatedTableId.set(null);
    this.currentTableState.set(null);
    this.toast.info('Сървърът се рестартира. Стотинките ти са върнати.');
    setTimeout(() => this.auth.refreshProfile(), SERVER_RESTART_BALANCE_REFRESH_MS);
    this.router.navigate(['/lobby']);
  }

  private clearMembership(tableId: string): void {
    if (this.seatedTableId() === tableId) this.seatedTableId.set(null);
    this.removeWatchedTable(tableId);
  }

  /**
   * Replays this connection's table membership after a SignalR automatic reconnect.
   * OnDisconnectedAsync clears the server-side session lock as soon as the transport drops, and
   * a fresh reconnected connection isn't a member of any SignalR group anymore — without this,
   * a reconnected client silently stops receiving TableUpdated/RoundResult for every table it
   * was seated at or watching, and still gets auto-folded/removed by the disconnect-grace-period
   * timer regardless of the transport having "reconnected".
   */
  private async rejoinAfterReconnect(): Promise<void> {
    let seatRejoinOk = true;
    const seatedTableId = this.seatedTableId();
    if (seatedTableId) {
      try {
        await this.connection!.invoke('RejoinTable', seatedTableId);
        await this.connection!.invoke('RequestTableState', seatedTableId);
      } catch {
        seatRejoinOk = false;
        this.seatedTableId.set(null);
        this.currentTableState.set(null);
        this.toast.error('Връзката беше прекъсната твърде дълго. Върнат си в лобито.');
        this.router.navigate(['/lobby']);
      }
    }

    for (const tableId of this.watchedTableIds()) {
      try {
        await this.connection!.invoke('WatchTable', tableId);
      } catch {
        // Password-protected tables (or any other rejection) fail here since we don't retain
        // the password — skip silently; the existing page flow re-prompts for it.
      }
    }

    if (seatRejoinOk) {
      this.toast.success('Връзката е възстановена.');
    }
  }

  ngOnDestroy(): void {
    this._stopping = true;
    this._profileRefreshSub.unsubscribe();
    this.connection?.stop();
  }
}

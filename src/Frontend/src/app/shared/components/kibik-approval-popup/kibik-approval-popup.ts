import { Component, OnInit, OnDestroy, inject, signal } from '@angular/core';
import { GameHubService } from '../../../services/game-hub.service';
import { Subscription } from 'rxjs';

interface KibikRequest {
  tableId:     string;
  playerId:    string;
  displayName: string;
  type:        'watch' | 'join';
  chips?:      number;
  avatarUrl?:  string | null;
  offsetX?:    number | null;
  offsetY?:    number | null;
  zoom?:       number | null;
}

@Component({
  selector: 'app-kibik-approval-popup',
  standalone: true,
  template: `
    @if (request()) {
      <div class="kibik-popup">
        <div class="kibik-popup__header">
          @if (request()!.type === 'watch') {
            <span class="kibik-popup__icon">👁</span>
            <span class="kibik-popup__label">Заявка за Кибик</span>
          } @else {
            <span class="kibik-popup__icon">♠</span>
            <span class="kibik-popup__label">Иска да играе</span>
          }
          <span class="kibik-popup__timer">{{ secondsLeft() }}с</span>
        </div>
        <div class="kibik-popup__body">
          <strong>{{ request()!.displayName }}</strong>
          @if (request()!.type === 'join' && request()!.chips) {
            <span class="kibik-popup__chips">с {{ request()!.chips }} ст.</span>
          }
        </div>
        <div class="kibik-popup__actions">
          <button class="btn btn--approve" (click)="approve()">Одобри</button>
          <button class="btn btn--deny"    (click)="deny()">Откажи</button>
        </div>
      </div>
    }
  `,
  styles: [`
    .kibik-popup {
      position: fixed; bottom: 1.5rem; right: 1.5rem; z-index: 2000;
      background: #1a1a2e; border: 1px solid #e8c86a; border-radius: 10px;
      padding: 1rem 1.25rem; min-width: 240px; box-shadow: 0 4px 20px rgba(0,0,0,.5);
    }
    .kibik-popup__header {
      display: flex; align-items: center; gap: .5rem; margin-bottom: .5rem;
    }
    .kibik-popup__icon  { font-size: 1.2rem; }
    .kibik-popup__label { flex: 1; color: #e8c86a; font-weight: 600; font-size: .9rem; }
    .kibik-popup__timer { color: #aaa; font-size: .85rem; }
    .kibik-popup__body  { color: #eee; font-size: .95rem; margin-bottom: .75rem; }
    .kibik-popup__chips { color: #aaa; font-size: .85rem; margin-left: .4rem; }
    .kibik-popup__actions { display: flex; gap: .5rem; }
    .btn { padding: .45rem 1rem; border-radius: 6px; border: none; font-size: .85rem; cursor: pointer; }
    .btn--approve { background: #2e7d32; color: #fff; }
    .btn--deny    { background: #7d2e2e; color: #fff; }
    .btn--approve:hover { background: #1b5e20; }
    .btn--deny:hover    { background: #5d1818; }
  `],
})
export class KibikApprovalPopupComponent implements OnInit, OnDestroy {
  private readonly hub = inject(GameHubService);

  readonly request    = signal<KibikRequest | null>(null);
  readonly secondsLeft = signal(60);

  private _subs: Subscription[] = [];
  private _timer: ReturnType<typeof setInterval> | null = null;

  ngOnInit(): void {
    this._subs.push(
      this.hub.kibikRequested$.subscribe(p =>
        this._showRequest({ ...p, type: 'watch' })
      ),
      this.hub.kibikJoinRequested$.subscribe(p =>
        this._showRequest({ ...p, type: 'join' })
      ),
    );
  }

  approve(): void {
    const req = this.request();
    if (!req) return;
    if (req.type === 'watch') {
      this.hub.approveKibik(req.tableId, req.playerId).catch(() => {});
    } else {
      this.hub.approveKibikJoin(req.tableId, req.playerId, req.chips ?? 0, req.avatarUrl ?? null, req.offsetX ?? null, req.offsetY ?? null, req.zoom ?? null).catch(() => {});
    }
    this._dismiss();
  }

  deny(): void {
    const req = this.request();
    if (!req) return;
    if (req.type === 'watch') {
      this.hub.denyKibik(req.tableId, req.playerId).catch(() => {});
    } else {
      this.hub.denyKibikJoin(req.tableId, req.playerId).catch(() => {});
    }
    this._dismiss();
  }

  private _showRequest(req: KibikRequest): void {
    this._dismiss();
    this.request.set(req);
    this.secondsLeft.set(60);
    this._timer = setInterval(() => {
      const next = this.secondsLeft() - 1;
      if (next <= 0) { this.deny(); }
      else           { this.secondsLeft.set(next); }
    }, 1000);
  }

  private _dismiss(): void {
    if (this._timer !== null) { clearInterval(this._timer); this._timer = null; }
    this.request.set(null);
  }

  ngOnDestroy(): void {
    this._dismiss();
    this._subs.forEach(s => s.unsubscribe());
  }
}

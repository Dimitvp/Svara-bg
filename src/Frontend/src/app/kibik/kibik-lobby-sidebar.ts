import { Component, OnInit, OnDestroy, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { interval, Subscription } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { KibikStateService } from '../services/kibik-state.service';
import { GameHubService } from '../services/game-hub.service';
import { ToastService } from '../shared/services/toast.service';
import { TableSummary } from '../shared/models/table.model';
import { environment } from '../../environments/environment';

@Component({
  selector: 'app-kibik-lobby-sidebar',
  standalone: true,
  template: `
    <div class="kls">
      <div class="kls__header">
        <span>Маси</span>
        <span class="kls__count">{{ kibikState.watchedTables().length }}/4</span>
      </div>

      @if (loading()) {
        <p class="kls__msg">Зареждане…</p>
      } @else if (tables().length === 0) {
        <p class="kls__msg">Няма отворени маси.</p>
      } @else {
        <ul class="kls__list">
          @for (t of tables(); track t.tableId) {
            @if (t.allowKibik) {
              <li class="kls__item"
                  [class.kls__item--watching]="isWatching(t.tableId)"
                  [class.kls__item--full]="!canAdd()">
                <div class="kls__name">{{ t.name }}</div>
                <div class="kls__meta">
                  {{ t.seatsOccupied }}/{{ t.seatsTotal }} · Вход {{ t.anteAmount }}
                </div>
                @if (!isWatching(t.tableId)) {
                  <button
                    class="kls__btn"
                    [disabled]="!canAdd()"
                    (click)="watchTable(t)"
                  >👁 Гледай</button>
                } @else {
                  <span class="kls__watching-label">👁 Гледаш</span>
                }
              </li>
            }
          }
        </ul>
      }
    </div>
  `,
  styles: [`
    .kls { display: flex; flex-direction: column; height: 100%; color: #eee; }
    .kls__header {
      display: flex; justify-content: space-between; align-items: center;
      padding: .5rem .75rem; background: #1a1a2e; border-bottom: 1px solid #2a2a3e;
      color: #e8c86a; font-weight: 600; font-size: .85rem;
    }
    .kls__count { color: #aaa; font-size: .8rem; font-weight: 400; }
    .kls__msg   { padding: .75rem; color: #888; font-size: .82rem; }
    .kls__list  { list-style: none; margin: 0; padding: 0; overflow-y: auto; flex: 1; }
    .kls__item  { padding: .5rem .75rem; border-bottom: 1px solid #1e1e2e; }
    .kls__item--watching { background: rgba(232,200,106,.06); }
    .kls__name  { font-size: .85rem; font-weight: 600; margin-bottom: 2px; }
    .kls__meta  { font-size: .75rem; color: #888; margin-bottom: .35rem; }
    .kls__btn   {
      padding: .25rem .6rem; border-radius: 5px;
      background: transparent; border: 1px solid #e8c86a; color: #e8c86a;
      font-size: .75rem; cursor: pointer;
    }
    .kls__btn:hover   { background: rgba(232,200,106,.12); }
    .kls__btn:disabled { opacity: .4; cursor: not-allowed; }
    .kls__watching-label { font-size: .75rem; color: #e8c86a; }
  `],
})
export class KibikLobbySidebarComponent implements OnInit, OnDestroy {
  private readonly http       = inject(HttpClient);
  readonly kibikState          = inject(KibikStateService);
  private readonly hub        = inject(GameHubService);
  private readonly toast      = inject(ToastService);

  readonly tables  = signal<TableSummary[]>([]);
  readonly loading = signal(true);

  private _pollSub?: Subscription;

  ngOnInit(): void {
    this._load();
    this._pollSub = interval(6000)
      .pipe(switchMap(() => this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`)))
      .subscribe({ next: t => this.tables.set(t), error: () => {} });
  }

  isWatching(tableId: string): boolean {
    return this.kibikState.watchedTables().some(t => t.tableId === tableId);
  }

  canAdd(): boolean {
    return this.kibikState.watchedTables().length < 4;
  }

  async watchTable(table: TableSummary): Promise<void> {
    try {
      await this.hub.watchTable(table.tableId);
      this.kibikState.addTable(table.tableId, table.name);
    } catch (err: unknown) {
      this.toast.error('Грешка при свързване като кибик.');
    }
  }

  ngOnDestroy(): void {
    this._pollSub?.unsubscribe();
  }

  private _load(): void {
    this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`).subscribe({
      next: t => { this.tables.set(t); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }
}

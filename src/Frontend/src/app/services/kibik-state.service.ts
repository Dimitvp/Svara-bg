import { Injectable, inject, signal, computed } from '@angular/core';
import { Router } from '@angular/router';
import { GameHubService } from './game-hub.service';

export interface WatchedTable {
  tableId: string;
  name:    string;
}

@Injectable({ providedIn: 'root' })
export class KibikStateService {
  private readonly router = inject(Router);
  private readonly hub    = inject(GameHubService);

  readonly watchedTables = signal<WatchedTable[]>([]);
  readonly isKibikMode   = computed(() => this.watchedTables().length > 0);
  readonly showLobby     = computed(() => this.watchedTables().length < 4);

  addTable(tableId: string, name: string): void {
    const current = this.watchedTables();
    if (current.length >= 4) return;
    if (current.some(t => t.tableId === tableId)) return;
    this.watchedTables.update(tables => [...tables, { tableId, name }]);
    if (!this.router.url.startsWith('/kibik')) {
      this.router.navigate(['/kibik']);
    }
  }

  removeTable(tableId: string): void {
    // ngOnDestroy of the destroyed game-table component calls hub.stopWatching — no need to do it here too
    this.watchedTables.update(tables => tables.filter(t => t.tableId !== tableId));
    if (this.watchedTables().length === 0) {
      this.router.navigate(['/lobby']);
    }
  }

  switchToPlay(tableId: string): void {
    // ngOnDestroy of each destroyed component handles hub.stopWatching;
    // the joining table skips it because _transitionedToPlayer = true
    this.watchedTables.set([]);
    this.router.navigate(['/table', tableId]);
  }

  clearAll(): void {
    // ngOnDestroy of each component handles hub.stopWatching
    this.watchedTables.set([]);
  }
}

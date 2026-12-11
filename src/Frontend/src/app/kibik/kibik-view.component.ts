import { Component, OnInit, OnDestroy, inject, computed, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { KibikStateService } from '../services/kibik-state.service';
import { GameHubService } from '../services/game-hub.service';
import { GameTableComponent } from '../game/game-table';
import { KibikLobbySidebarComponent } from './kibik-lobby-sidebar';

@Component({
  selector: 'app-kibik-view',
  standalone: true,
  imports: [GameTableComponent, KibikLobbySidebarComponent],
  templateUrl: './kibik-view.component.html',
  styleUrl:    './kibik-view.component.scss',
})
export class KibikViewComponent implements OnInit, OnDestroy {
  readonly kibikState = inject(KibikStateService);
  private readonly hub    = inject(GameHubService);
  private readonly router = inject(Router);

  readonly watchedTables  = computed(() => this.kibikState.watchedTables());
  readonly showLobby      = computed(() => this.kibikState.showLobby());
  readonly sidebarOpen    = signal(true);

  readonly gridClass = computed(() => {
    const count = this.watchedTables().length;
    return `kibik-grid kibik-grid--${count}`;
  });

  private _sub?: Subscription;

  ngOnInit(): void {
    if (this.watchedTables().length === 0) {
      this.router.navigate(['/lobby']);
    }
  }

  closeTable(tableId: string): void {
    this.kibikState.removeTable(tableId);
  }

  toggleSidebar(): void {
    this.sidebarOpen.update(v => !v);
  }

  ngOnDestroy(): void {
    this._sub?.unsubscribe();
    // Stop watching all remaining tables when navigating away from /kibik.
    // Child GameTableComponents' ngOnDestroy will see stillWatched=true and skip
    // stopWatching, so the parent must clean up here.
    for (const t of this.kibikState.watchedTables()) {
      this.hub.stopWatching(t.tableId).catch(() => {});
    }
    this.kibikState.clearAll();
  }

  trackById(_: number, item: { tableId: string }): string {
    return item.tableId;
  }
}

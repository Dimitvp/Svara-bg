import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { pickQuickPlayTable, quickPlayBuyIn } from '../lobby/quick-play.util';
import { TableSummary } from '../shared/models/table.model';
import { GameHubService } from './game-hub.service';

/** "Играй сега": from the front page straight to a seat at a live table. */
@Injectable({ providedIn: 'root' })
export class QuickPlayService {
  private readonly http   = inject(HttpClient);
  private readonly auth   = inject(AuthService);
  private readonly hub    = inject(GameHubService);
  private readonly router = inject(Router);

  /** Rejects only when no session could be started; without a seat the player lands in the lobby. */
  async start(): Promise<void> {
    await this.auth.ready;
    // Someone who has been here before keeps their account and chips.
    if (!this.auth.isAuthenticated()) await this.auth.startGuestSession();

    const tableId = await this.takeSeat().catch(() => null);
    await this.router.navigate(tableId ? ['/table', tableId] : ['/lobby']);
  }

  private async takeSeat(): Promise<string | null> {
    const tables = await firstValueFrom(this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`));
    const table  = pickQuickPlayTable(tables, this.auth.chips());
    if (!table) return null;

    await this.hub.joinTable(table.tableId, quickPlayBuyIn(table, this.auth.chips()));
    return table.tableId;
  }
}

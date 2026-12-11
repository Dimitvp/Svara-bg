import { Component, NgZone, OnDestroy, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ChatHubService } from '../../../services/chat-hub.service';
import { TableSummary } from '../../models/table.model';

interface PendingInvite {
  fromUserId:   string;
  fromUserName: string;
  tableId:      string;
  expiresAt:    number;
  tableName:    string;
  anteAmount:   number;
  playerCount:  number;
  totalSeats:   number;
  rules:        string[];
}

@Component({
  selector: 'app-table-invite-modal',
  standalone: true,
  imports: [DecimalPipe],
  templateUrl: './table-invite-modal.html',
  styleUrl: './table-invite-modal.scss',
})
export class TableInviteModalComponent implements OnDestroy {
  private readonly chatHub = inject(ChatHubService);
  private readonly router  = inject(Router);
  private readonly http    = inject(HttpClient);
  private readonly zone    = inject(NgZone);

  readonly invite      = signal<PendingInvite | null>(null);
  readonly secondsLeft = signal(30);

  private _intervalId: ReturnType<typeof setInterval> | null = null;

  constructor() {
    this.chatHub.tableInviteReceived$.subscribe(p => {
      this.zone.run(async () => {
        this._clearInterval();

        let tableName   = 'Непозната маса';
        let anteAmount  = 0;
        let playerCount = 0;
        let totalSeats  = 0;
        let rules: string[] = [];

        try {
          const tables = await firstValueFrom(
            this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`)
          );
          const found = tables.find(t => t.tableId === p.tableId);
          if (found) {
            tableName   = found.name;
            anteAmount  = found.anteAmount;
            playerCount = found.seatsOccupied;
            totalSeats  = found.seatsTotal;
            rules       = this._buildRules(found);
          }
        } catch {
          // silent — modal still shows with default fallback values
        }

        this.invite.set({ ...p, expiresAt: Date.now() + 30_000, tableName, anteAmount, playerCount, totalSeats, rules });
        this.secondsLeft.set(30);
        this._intervalId = setInterval(() => {
          this.secondsLeft.update(s => s - 1);
          if (this.secondsLeft() <= 0) this.dismiss();
        }, 1000);
      });
    });
  }

  accept(): void {
    const tableId = this.invite()?.tableId;
    this.dismiss();
    if (tableId) this.router.navigateByUrl('/table/' + tableId);
  }

  dismiss(): void {
    this._clearInterval();
    this.invite.set(null);
    this.secondsLeft.set(30);
  }

  ngOnDestroy(): void {
    this._clearInterval();
  }

  private _clearInterval(): void {
    if (this._intervalId !== null) {
      clearInterval(this._intervalId);
      this._intervalId = null;
    }
  }

  private _buildRules(t: TableSummary): string[] {
    const chips: string[] = [];
    const sevens = t.threeSevensVariant === 'SevensBeat' ? '34 т.'
      : t.threeSevensVariant === 'AcesBeat' ? '32.5 т.'
      : '21 т.';
    chips.push(sevens);
    if (t.twoSevensEnabled) chips.push('23 т.');
    return chips;
  }
}

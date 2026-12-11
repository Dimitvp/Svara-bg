import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { ChipHistoryEntry } from '../shared/models/auth.model';
import { environment } from '../../environments/environment';

const REASON_LABELS: Record<string, string> = {
  DailyRecoveryEmpty:   'Дневно попълване (празен баланс)',
  DailyRecoveryLow:     'Дневно попълване (нисък баланс)',
  WeeklyBonusStandard:  'Седмичен бонус',
  WeeklyBonusActive:    'Седмичен бонус (активен играч)',
  AdminAdjustment:      'Корекция от администратор',
  DailyStreakBonus:     'Ежедневен бонус',
};

@Component({
  selector: 'app-chip-history',
  imports: [DatePipe, DecimalPipe, NavbarComponent, FooterComponent],
  templateUrl: './chip-history.html',
  styleUrl: './chip-history.scss',
})
export class ChipHistoryComponent implements OnInit {
  private readonly http = inject(HttpClient);

  readonly entries = signal<ChipHistoryEntry[]>([]);
  readonly loading = signal(true);
  readonly error   = signal<string | null>(null);

  ngOnInit(): void {
    this.http.get<ChipHistoryEntry[]>(`${environment.identityUrl}/account/profile/chips/history`)
      .subscribe({
        next:  rows => { this.entries.set(rows); this.loading.set(false); },
        error: ()   => { this.error.set('Грешка при зареждане на историята.'); this.loading.set(false); },
      });
  }

  reasonLabel(reason: string): string {
    return REASON_LABELS[reason] ?? reason;
  }
}

import { Component, OnInit, inject, signal } from '@angular/core';
import { DecimalPipe, PercentPipe, DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { StatsService } from '../services/stats.service';
import { PlayerStats, RoundHistoryEntry, VariantStatsEntry } from '../shared/models/stats.model';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-player-stats',
  imports: [DecimalPipe, PercentPipe, DatePipe, RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './player-stats.html',
  styleUrl: './player-stats.scss',
})
export class PlayerStatsComponent implements OnInit {
  private readonly statsService = inject(StatsService);
  private readonly route        = inject(ActivatedRoute);

  readonly stats          = signal<PlayerStats | null>(null);
  readonly history        = signal<RoundHistoryEntry[]>([]);
  readonly cursor         = signal<string | null>(null);
  readonly variantStats   = signal<VariantStatsEntry[]>([]);
  readonly loading        = signal(true);
  readonly histLoading    = signal(false);
  readonly variantLoading = signal(false);
  readonly error          = signal<string | null>(null);
  readonly histError      = signal<string | null>(null);
  readonly variantError   = signal<string | null>(null);

  private playerId = '';

  ngOnInit(): void {
    this.playerId = this.route.snapshot.paramMap.get('id') ?? '';
    this.loadStats();
    this.loadHistory();
    this.loadVariantStats();
  }

  loadMore(): void {
    if (!this.cursor()) return;
    this.loadHistory(this.cursor()!);
  }

  winRate(): number {
    const s = this.stats();
    if (!s || !s.totalRounds) return 0;
    return s.totalWins / s.totalRounds;
  }

  outcome(row: RoundHistoryEntry): string {
    if (row.folded)       return 'fold';
    if (row.wasSvarka)    return 'svarka';
    if (row.netChips > 0) return 'win';
    return 'loss';
  }

  outcomeLabel(key: string): string {
    const map: Record<string, string> = {
      win:    'Победа',
      loss:   'Загуба',
      fold:   'Пас',
      svarka: 'Сварка',
    };
    return map[key] ?? key;
  }

  combinationLabel(raw: string | null): string {
    if (!raw) return '—';
    const map: Record<string, string> = {
      HighCard:     'Най-висока карта',
      Flush:        'Флъш',
      TwoAces:      'Два аса',
      TwoSevens:    'Две седмици',
      ThreeOfAKind: 'Тройка',
      ThreeSevens:  'Три седмици',
      ThreeAces:    'Три аса',
    };
    return map[raw] ?? raw;
  }

  variantLabel(v: VariantStatsEntry): string {
    const variantMap: Record<string, string> = {
      SevensBeat: 'Вар. А — 7-ки печелят',
      AcesBeat:   'Вар. Б — Асове печелят',
      Standard:   'Вар. В — стандартен',
    };
    const label = variantMap[v.threeSevensVariant] ?? v.threeSevensVariant;
    return v.twoSevensEnabled ? `${label} + две 7-ки` : label;
  }

  variantWinRate(v: VariantStatsEntry): number {
    return v.roundsPlayed ? v.roundsWon / v.roundsPlayed : 0;
  }

  private loadStats(): void {
    this.loading.set(true);
    this.statsService.getPlayerStats(this.playerId).subscribe({
      next:  s  => { this.stats.set(s); this.loading.set(false); },
      error: () => { this.error.set('Грешка при зареждане на профила.'); this.loading.set(false); },
    });
  }

  private loadHistory(cursor?: string): void {
    this.histLoading.set(true);
    this.histError.set(null);
    this.statsService.getPlayerHistory(this.playerId, cursor).subscribe({
      next: page => {
        this.history.update(h => [...h, ...page.items]);
        this.cursor.set(page.nextCursor);
        this.histLoading.set(false);
      },
      error: () => {
        this.histLoading.set(false);
        this.histError.set('Грешка при зареждане на историята. Опитай отново.');
      },
    });
  }

  private loadVariantStats(): void {
    this.variantLoading.set(true);
    this.statsService.getVariantStats(this.playerId).subscribe({
      next:  rows => { this.variantStats.set(rows); this.variantLoading.set(false); },
      error: ()   => { this.variantError.set('Грешка при зареждане.'); this.variantLoading.set(false); },
    });
  }
}

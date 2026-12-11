import { Component, OnInit, inject, signal } from '@angular/core';
import { DecimalPipe, PercentPipe } from '@angular/common';
import { Router } from '@angular/router';
import { StatsService } from '../services/stats.service';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { LeaderboardEntry, LeaderboardPeriod } from '../shared/models/stats.model';

@Component({
  selector: 'app-leaderboard',
  imports: [DecimalPipe, PercentPipe, NavbarComponent, FooterComponent],
  templateUrl: './leaderboard.html',
  styleUrl: './leaderboard.scss',
})
export class LeaderboardComponent implements OnInit {
  private readonly stats  = inject(StatsService);
  private readonly router = inject(Router);

  readonly entries  = signal<LeaderboardEntry[]>([]);
  readonly loading  = signal(true);
  readonly error    = signal<string | null>(null);
  readonly period   = signal<LeaderboardPeriod>('alltime');

  readonly periods: { value: LeaderboardPeriod; label: string }[] = [
    { value: 'alltime', label: 'Всички времена' },
    { value: 'weekly',  label: 'Тази седмица' },
    { value: 'daily',   label: 'Днес' },
  ];

  ngOnInit(): void {
    this.load();
  }

  selectPeriod(p: LeaderboardPeriod): void {
    if (p === this.period()) return;
    this.period.set(p);
    this.load();
  }

  openPlayer(entry: LeaderboardEntry): void {
    this.router.navigate(['/players', entry.playerId]);
  }

  winRate(entry: LeaderboardEntry): number {
    if (!entry.totalRounds) return 0;
    return entry.totalWins / entry.totalRounds;
  }

  private load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.stats.getLeaderboard(this.period()).subscribe({
      next:  rows => { this.entries.set(rows); this.loading.set(false); },
      error: ()   => { this.error.set('Грешка при зареждане на класацията.'); this.loading.set(false); },
    });
  }
}

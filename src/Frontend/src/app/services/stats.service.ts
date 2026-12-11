import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  LeaderboardEntry, LeaderboardPeriod,
  PlayerStats, RoundHistoryPage, VariantStatsEntry,
} from '../shared/models/stats.model';

@Injectable({ providedIn: 'root' })
export class StatsService {
  private readonly http = inject(HttpClient);
  private readonly base = environment.statsApiUrl;

  getLeaderboard(period: LeaderboardPeriod, limit = 50): Observable<LeaderboardEntry[]> {
    return this.http.get<LeaderboardEntry[]>(`${this.base}/leaderboard`, {
      params: { period, limit: limit.toString() },
    });
  }

  getPlayerStats(playerId: string): Observable<PlayerStats> {
    return this.http.get<PlayerStats>(`${this.base}/players/${playerId}/stats`);
  }

  getPlayerHistory(playerId: string, cursor?: string, limit = 20): Observable<RoundHistoryPage> {
    const params: Record<string, string> = { limit: limit.toString() };
    if (cursor) params['cursor'] = cursor;
    return this.http.get<RoundHistoryPage>(`${this.base}/players/${playerId}/history`, { params });
  }

  getVariantStats(playerId: string): Observable<VariantStatsEntry[]> {
    return this.http.get<VariantStatsEntry[]>(`${this.base}/players/${playerId}/stats/by-variant`);
  }
}

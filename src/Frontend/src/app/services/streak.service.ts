import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';
import { StreakStatus, StreakClaimResult } from '../shared/models/streak.model';

// Guests get a 400 from both endpoints (no streak for trial accounts) — treated as
// "nothing to show" rather than an error, since the lobby renders the bar only when
// `status()` is non-null.
@Injectable({ providedIn: 'root' })
export class StreakService {
  private readonly http  = inject(HttpClient);
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly status = signal<StreakStatus | null>(null);

  async refresh(): Promise<void> {
    try {
      const status = await firstValueFrom(
        this.http.get<StreakStatus>(`${environment.identityUrl}/account/profile/streak`),
      );
      this.status.set(status);
    } catch {
      this.status.set(null);
    }
  }

  // Safe to call opportunistically (lobby load, hand end) — a day already claimed or
  // a day with no rounds played yet just comes back with claimed: false and no toast.
  async claim(): Promise<void> {
    try {
      const result = await firstValueFrom(
        this.http.post<StreakClaimResult>(`${environment.identityUrl}/account/profile/streak/claim`, {}),
      );
      this.status.set(result.status);
      if (result.claimed) {
        this.toast.success(`+${result.amountGranted} чипа · ден ${result.status.streakDay} 🔥`);
        this.auth.refreshProfile();
      }
    } catch {
      // best-effort — the lobby's status bar simply won't advance this time
    }
  }
}

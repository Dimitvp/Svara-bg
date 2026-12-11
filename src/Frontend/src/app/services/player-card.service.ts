import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { PlayerCardDto, PlayerCardState } from '../shared/models/player-card.model';

@Injectable({ providedIn: 'root' })
export class PlayerCardService {
  private readonly http = inject(HttpClient);

  readonly state   = signal<PlayerCardState | null>(null);
  readonly loading = signal(false);

  async open(userId: string, anchorX: number, anchorY: number): Promise<void> {
    // Close any existing popup first
    this.state.set(null);
    this.loading.set(true);

    try {
      const card = await firstValueFrom(
        this.http.get<PlayerCardDto>(`${environment.chatApiUrl}/users/${userId}/card`)
      );
      this.state.set({ card, anchorX, anchorY });
    } catch {
      // Silently fail — popup simply doesn't appear
    } finally {
      this.loading.set(false);
    }
  }

  close(): void {
    this.state.set(null);
  }

  updateFriendshipStatus(
    status: PlayerCardDto['friendshipStatus'],
    friendRequestId: string | null = null
  ): void {
    const current = this.state();
    if (!current) return;
    this.state.set({
      ...current,
      card: { ...current.card, friendshipStatus: status, friendRequestId },
    });
  }
}

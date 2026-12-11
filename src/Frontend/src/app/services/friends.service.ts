import { Injectable, NgZone, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { ChatHubService } from './chat-hub.service';
import { ChatApiService } from './chat-api.service';
import { ToastService } from '../shared/services/toast.service';
import {
  FriendDto,
  FriendRequestDto,
  PlayerSearchResult,
} from '../shared/models/friends.model';

@Injectable({ providedIn: 'root' })
export class FriendsService {
  private readonly http   = inject(HttpClient);
  private readonly hub    = inject(ChatHubService);
  private readonly api    = inject(ChatApiService);
  private readonly toast  = inject(ToastService);
  private readonly router = inject(Router);
  private readonly zone   = inject(NgZone);

  readonly friends         = signal<FriendDto[]>([]);
  readonly pendingRequests = signal<FriendRequestDto[]>([]);
  readonly pendingCount    = computed(() => this.pendingRequests().length);
  readonly loading         = signal(false);

  constructor() {
    this.subscribeToHubEvents();
  }

  async loadFriends(): Promise<void> {
    this.loading.set(true);
    try {
      const [fr, rq] = await Promise.all([
        firstValueFrom(
          this.http.get<{ friends: FriendDto[] }>(`${environment.chatApiUrl}/friends`)
        ),
        firstValueFrom(
          this.http.get<{ requests: FriendRequestDto[] }>(`${environment.chatApiUrl}/friends/requests`)
        ),
      ]);
      this.friends.set(fr.friends);
      this.pendingRequests.set(rq.requests);
    } finally {
      this.loading.set(false);
    }
  }

  async sendRequest(targetUserId: string): Promise<void> {
    await this.hub.sendFriendRequest(targetUserId);
  }

  async acceptRequest(requestId: string): Promise<void> {
    await this.hub.acceptFriendRequest(requestId);
    // Hub event FriendRequestAccepted will add the friend; only remove pending here
    this.pendingRequests.update(list => list.filter(r => r.requestId !== requestId));
  }

  async declineRequest(requestId: string): Promise<void> {
    await this.hub.declineFriendRequest(requestId);
    this.pendingRequests.update(list => list.filter(r => r.requestId !== requestId));
  }

  async removeFriend(friendId: string): Promise<void> {
    await this.hub.removeFriend(friendId);
    this.friends.update(list => list.filter(f => f.friendId !== friendId));
  }

  async blockUser(targetUserId: string): Promise<void> {
    await firstValueFrom(
      this.http.post(`${environment.chatApiUrl}/users/${targetUserId}/block`, {})
    );
    this.friends.update(list => list.filter(f => f.friendId !== targetUserId));
  }

  async searchPlayers(query: string): Promise<PlayerSearchResult[]> {
    if (query.trim().length < 2) return [];
    const result = await firstValueFrom(this.api.searchUsers(query));
    const myFriendIds          = new Set(this.friends().map(f => f.friendId));
    const myPendingReceivedIds = new Set(this.pendingRequests().map(r => r.requesterId));
    return result.users.map(u => ({
      userId:   u.userId,
      username: u.username,
      friendshipStatus:
        myFriendIds.has(u.userId)          ? 'friends'
        : myPendingReceivedIds.has(u.userId) ? 'pending_received'
        : 'none',
    }));
  }

  private subscribeToHubEvents(): void {
    this.hub.friendRequestReceived$.subscribe(payload => {
      const req: FriendRequestDto = {
        requestId:    payload.requestId,
        requesterId:  payload.requesterId,
        requesterName: payload.requesterName,
        sentAt:       payload.sentAt,
      };
      this.pendingRequests.update(list => [req, ...list]);
      this.toast.info(`${payload.requesterName} те покани за приятел`);
    });

    this.hub.friendRequestAccepted$.subscribe(payload => {
      this.friends.update(list => {
        if (list.some(f => f.friendId === payload.friendId)) return list;
        return [{ friendId: payload.friendId, friendName: payload.friendName, isOnline: true }, ...list];
      });
      // Clean pending in case the event fires before acceptRequest() removes it
      this.pendingRequests.update(list => list.filter(r => r.requesterId !== payload.friendId));
      this.toast.success(`${payload.friendName} прие поканата ти`);
    });

    this.hub.friendRequestDeclined$.subscribe(requestId => {
      this.pendingRequests.update(list => list.filter(r => r.requestId !== requestId));
    });

    this.hub.friendRemoved$.subscribe(userId => {
      this.friends.update(list => list.filter(f => f.friendId !== userId));
    });

    this.hub.friendCameOnline$.subscribe(payload => {
      this.friends.update(list =>
        list.map(f => f.friendId === payload.userId ? { ...f, isOnline: true } : f)
      );
      this.toast.info(`🟢 ${payload.userName} е онлайн`);
    });

    this.hub.friendWentOffline$.subscribe(userId => {
      this.friends.update(list =>
        list.map(f => f.friendId === userId ? { ...f, isOnline: false } : f)
      );
    });

    this.hub.friendCreatedTable$.subscribe(payload => {
      this.zone.run(() => {
        this.toast.info(`🃏 ${payload.fromUserName} отвори маса "${payload.tableName}"`, {
          action: {
            label: 'Присъедини се',
            onClick: () => this.router.navigate(['/lobby'], { queryParams: { joinTable: payload.tableId } }),
          },
          duration: 10000,
        });
      });
    });

    this.hub.friendJoinedTable$.subscribe(payload => {
      this.zone.run(() => {
        this.toast.info(`🃏 ${payload.fromUserName} се присъедини към маса "${payload.tableName}"`, {
          action: {
            label: 'Присъедини се',
            onClick: () => this.router.navigate(['/lobby'], { queryParams: { joinTable: payload.tableId } }),
          },
          duration: 10000,
        });
      });
    });
  }
}

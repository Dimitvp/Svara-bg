import {
  Component, DestroyRef, OnInit,
  computed, inject, signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subject, of } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, filter, finalize, switchMap } from 'rxjs';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { FriendsService } from '../services/friends.service';
import { PlayerCardService } from '../services/player-card.service';
import { ToastService } from '../shared/services/toast.service';
import { FriendDto, FriendRequestDto, PlayerSearchResult } from '../shared/models/friends.model';

type Tab = 'friends' | 'requests' | 'search';

@Component({
  selector: 'app-friends',
  standalone: true,
  imports: [FormsModule, NavbarComponent, FooterComponent],
  templateUrl: './friends.html',
  styleUrl: './friends.scss',
})
export class FriendsComponent implements OnInit {
  readonly svc        = inject(FriendsService);
  readonly toast      = inject(ToastService);
  readonly playerCard = inject(PlayerCardService);
  private readonly destroyRef = inject(DestroyRef);

  readonly activeTab     = signal<Tab>('friends');
  readonly searchQuery   = signal('');
  readonly searchResults = signal<PlayerSearchResult[]>([]);
  readonly searching     = signal(false);
  readonly searchError   = signal<string | null>(null);
  readonly confirmRemoveId = signal<string | null>(null);

  readonly onlineFriends  = computed(() => this.svc.friends().filter(f =>  f.isOnline));
  readonly offlineFriends = computed(() => this.svc.friends().filter(f => !f.isOnline));

  private readonly searchSubject = new Subject<string>();

  ngOnInit(): void {
    this.svc.loadFriends().catch(() => {});

    this.searchSubject.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      filter(q => q.length >= 2),
      switchMap(q => {
        this.searching.set(true);
        this.searchError.set(null);
        return of(q).pipe(
          switchMap(query => new Promise<PlayerSearchResult[]>(resolve =>
            this.svc.searchPlayers(query).then(resolve).catch(() => resolve([]))
          )),
          catchError(() => {
            this.searchError.set('Грешка при търсене.');
            return of([] as PlayerSearchResult[]);
          }),
          finalize(() => this.searching.set(false)),
        );
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(results => this.searchResults.set(results));
  }

  onSearchInput(value: string): void {
    this.searchQuery.set(value);
    if (value.length < 2) {
      this.searchResults.set([]);
      return;
    }
    this.searchSubject.next(value);
  }

  async onSendRequest(userId: string): Promise<void> {
    try {
      await this.svc.sendRequest(userId);
      this.searchResults.update(list =>
        list.map(p => p.userId === userId
          ? { ...p, friendshipStatus: 'pending_sent' as const }
          : p
        )
      );
      this.toast.success('Поканата е изпратена');
    } catch {
      this.toast.error('Неуспешна покана');
    }
  }

  async onAccept(req: FriendRequestDto): Promise<void> {
    try {
      await this.svc.acceptRequest(req.requestId);
    } catch {
      this.toast.error('Неуспешно приемане');
    }
  }

  async onDecline(req: FriendRequestDto): Promise<void> {
    try {
      await this.svc.declineRequest(req.requestId);
    } catch {
      this.toast.error('Неуспешен отказ');
    }
  }

  async onRemoveConfirmed(friend: FriendDto): Promise<void> {
    try {
      await this.svc.removeFriend(friend.friendId);
      this.confirmRemoveId.set(null);
    } catch {
      this.toast.error('Неуспешно премахване');
    }
  }

  openCard(userId: string, event: MouseEvent): void {
    event.stopPropagation();
    this.playerCard.open(userId, event.clientX, event.clientY);
  }

  statusLabel(status: string): string {
    switch (status) {
      case 'friends':          return 'Приятели';
      case 'pending_sent':     return 'Изпратена';
      case 'pending_received': return 'Получена';
      default:                 return '';
    }
  }
}

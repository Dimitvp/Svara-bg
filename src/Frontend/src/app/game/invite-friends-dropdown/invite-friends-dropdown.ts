import {
  Component, ElementRef, HostListener, computed, inject, signal,
} from '@angular/core';
import { FriendsService } from '../../services/friends.service';
import { GameHubService } from '../../services/game-hub.service';
import { ChatHubService } from '../../services/chat-hub.service';

@Component({
  selector: 'app-invite-friends-dropdown',
  standalone: true,
  imports: [],
  templateUrl: './invite-friends-dropdown.html',
  styleUrl: './invite-friends-dropdown.scss',
})
export class InviteFriendsDropdownComponent {
  private readonly elementRef = inject(ElementRef);
  readonly friends            = inject(FriendsService);
  readonly gameHub            = inject(GameHubService);
  private readonly chatHub    = inject(ChatHubService);

  readonly open = signal(false);
  readonly sent = signal<Set<string>>(new Set());

  readonly invitableFriends = computed(() => {
    const state     = this.gameHub.currentTableState();
    const seatedIds = state ? new Set(state.seats.map(s => s.playerId)) : null;
    return this.friends.friends().filter(f =>
      f.isOnline && (!seatedIds || !seatedIds.has(f.friendId))
    );
  });

  toggle(): void {
    const next = !this.open();
    this.open.set(next);
    if (next) this.sent.set(new Set());
  }

  async invite(friendId: string): Promise<void> {
    const tableId = this.gameHub.seatedTableId();
    if (!tableId) return;
    try {
      await this.chatHub.inviteToTable(friendId, tableId);
      this.sent.update(s => new Set([...s, friendId]));
    } catch {
      // silent fail
    }
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: Event): void {
    if (this.open() && !this.elementRef.nativeElement.contains(event.target as Node)) {
      this.open.set(false);
    }
  }
}

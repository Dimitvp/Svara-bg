import {
  Component, computed, inject, signal,
} from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { PlayerCardService } from '../../../services/player-card.service';
import { FriendsService } from '../../../services/friends.service';
import { ChatHubService } from '../../../services/chat-hub.service';
import { GameHubService } from '../../../services/game-hub.service';
import { AuthService } from '../../../auth/auth.service';
import { ToastService } from '../../services/toast.service';

@Component({
  selector: 'app-player-card',
  standalone: true,
  imports: [DecimalPipe],
  templateUrl: './player-card.html',
  styleUrl: './player-card.scss',
})
export class PlayerCardComponent {
  readonly svc      = inject(PlayerCardService);
  readonly friends  = inject(FriendsService);
  readonly chatHub  = inject(ChatHubService);
  readonly gameHub  = inject(GameHubService);
  readonly auth     = inject(AuthService);
  readonly toast    = inject(ToastService);

  readonly confirmRemove = signal(false);

  readonly card = computed(() => this.svc.state()?.card ?? null);

  readonly position = computed(() => {
    const s = this.svc.state();
    if (!s) return null;

    const popupW = 260;
    const popupH = 320;
    const margin = 12;
    const vw     = window.innerWidth;
    const vh     = window.innerHeight;

    let left = s.anchorX + margin;
    let top  = s.anchorY;

    if (left + popupW > vw - margin) left = s.anchorX - popupW - margin;
    if (top  + popupH > vh - margin) top  = vh - popupH - margin;
    if (left < margin)               left = margin;
    if (top  < margin)               top  = margin;

    return { left: `${left}px`, top: `${top}px` };
  });

  readonly isMe = computed(() => {
    const c = this.card();
    return c ? this.auth.playerId() === c.userId : false;
  });

  readonly initials = computed(() => {
    const c = this.card();
    if (!c) return '';
    return c.displayName.slice(0, 2).toUpperCase();
  });

  readonly winRate = computed(() => {
    const c = this.card();
    if (!c || c.totalRounds === 0) return '—';
    return `${Math.round((c.totalWins / c.totalRounds) * 100)}%`;
  });

  readonly isAlreadyAtMyTable = computed(() => {
    const c     = this.card();
    const state = this.gameHub.currentTableState();
    if (!c || !state) return false;
    return state.seats.some(s => s.playerId === c.userId);
  });

  readonly canInviteToTable = computed(() =>
    this.gameHub.seatedTableId() !== null && !this.isAlreadyAtMyTable()
  );

  async onSendRequest(): Promise<void> {
    const c = this.card();
    if (!c) return;
    try {
      await this.friends.sendRequest(c.userId);
      this.svc.updateFriendshipStatus('pending_sent', null);
    } catch {
      this.toast.error('Неуспешна покана');
    }
  }

  async onAcceptRequest(): Promise<void> {
    const c = this.card();
    if (!c || !c.friendRequestId) return;
    try {
      await this.friends.acceptRequest(c.friendRequestId);
      this.svc.updateFriendshipStatus('friends', c.friendRequestId);
    } catch {
      this.toast.error('Неуспешно приемане');
    }
  }

  async onDeclineRequest(): Promise<void> {
    const c = this.card();
    if (!c || !c.friendRequestId) return;
    try {
      await this.friends.declineRequest(c.friendRequestId);
      this.svc.updateFriendshipStatus('none', null);
    } catch {
      this.toast.error('Неуспешен отказ');
    }
  }

  async onRemove(): Promise<void> {
    const c = this.card();
    if (!c) return;
    try {
      await this.friends.removeFriend(c.userId);
      this.svc.updateFriendshipStatus('none', null);
      this.confirmRemove.set(false);
    } catch {
      this.toast.error('Неуспешно премахване');
    }
  }

  async onInviteToTable(): Promise<void> {
    const c       = this.card();
    const tableId = this.gameHub.seatedTableId();
    if (!c || !tableId) return;
    try {
      await this.chatHub.inviteToTable(c.userId, tableId);
      this.toast.success('Поканата е изпратена');
    } catch {
      this.toast.error('Неуспешна покана за маса');
    }
  }

  async onBlock(): Promise<void> {
    const c = this.card();
    if (!c) return;
    try {
      await this.friends.blockUser(c.userId);
      this.svc.close();
      this.toast.info('Потребителят е блокиран');
    } catch {
      this.toast.error('Неуспешно блокиране');
    }
  }
}

import { Injectable, NgZone, OnDestroy, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject, BehaviorSubject } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';
import { gameHubReconnectPolicy } from './game-hub.service';
import { GlobalChatMessage, DirectMessageDto, DirectMessagePageDto } from '../shared/models/chat.models';
import {
  FriendRequestReceivedPayload,
  FriendAcceptedPayload,
  FriendOnlinePayload,
} from '../shared/models/friends.model';

@Injectable({ providedIn: 'root' })
export class ChatHubService implements OnDestroy {
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly zone  = inject(NgZone);

  private connection: signalR.HubConnection | null = null;
  private _stopping = false;

  readonly globalMessage$    = new Subject<GlobalChatMessage>();
  readonly tableMessage$     = new Subject<GlobalChatMessage>();
  readonly directMessage$    = new Subject<DirectMessageDto>();
  readonly directHistory$    = new Subject<DirectMessagePageDto>();
  readonly recentGlobal$     = new Subject<GlobalChatMessage[]>();
  readonly messagesRead$     = new Subject<string>();
  readonly connected$        = new BehaviorSubject<boolean>(false);
  readonly connected         = signal(false);
  readonly unreadCount       = signal(0);
  readonly globalUnread      = signal(0);
  readonly tableUnread       = signal(0);

  /** Whether this client wants to be in the global chat group. The one canonical copy of chat
   *  group membership (with tableChatId) — a reconnect gets a new connection id that is in no
   *  group, so rejoinAfterReconnect() puts it back from here. Components must not keep their own. */
  readonly inGlobal          = signal(false);
  /** The table whose chat group this client wants to be in, or null. */
  readonly tableChatId       = signal<string | null>(null);

  readonly friendRequestReceived$ = new Subject<FriendRequestReceivedPayload>();
  readonly friendRequestAccepted$ = new Subject<FriendAcceptedPayload>();
  readonly friendRequestDeclined$ = new Subject<string>();
  readonly friendRemoved$         = new Subject<string>();
  readonly friendCameOnline$      = new Subject<FriendOnlinePayload>();
  readonly friendWentOffline$     = new Subject<string>();
  readonly tableInviteReceived$   = new Subject<{ fromUserId: string; fromUserName: string; tableId: string }>();
  readonly friendCreatedTable$    = new Subject<{ fromUserId: string; fromUserName: string; tableId: string; tableName: string }>();
  readonly friendJoinedTable$     = new Subject<{ fromUserId: string; fromUserName: string; tableId: string; tableName: string }>();

  async connect(): Promise<void> {
    const s = this.connection?.state;
    if (s === signalR.HubConnectionState.Connected ||
        s === signalR.HubConnectionState.Connecting ||
        s === signalR.HubConnectionState.Reconnecting) return;

    this._stopping = false;
    this.connection = new signalR.HubConnectionBuilder()
      .withUrl(environment.chatHubUrl, {
        accessTokenFactory: () => this.auth.getToken() ?? '',
      })
      .withAutomaticReconnect(gameHubReconnectPolicy)
      .configureLogging(signalR.LogLevel.None)
      .build();

    this.connection.on('GlobalMessage',        (m: GlobalChatMessage)      => this.zone.run(() => {
      this.globalUnread.update(n => n + 1);
      this.globalMessage$.next(m);
    }));
    this.connection.on('TableMessage',         (m: GlobalChatMessage)      => this.zone.run(() => {
      this.tableUnread.update(n => n + 1);
      this.tableMessage$.next(m);
    }));
    this.connection.on('DirectMessage',        (m: DirectMessageDto)       => this.zone.run(() => {
      this.directMessage$.next(m);
      if (m.fromUserId !== this.auth.playerId()) {
        this.unreadCount.update(n => n + 1);
      }
    }));
    this.connection.on('DirectHistory',        (p: DirectMessagePageDto)   => this.zone.run(() => this.directHistory$.next(p)));
    this.connection.on('RecentGlobalMessages', (msgs: GlobalChatMessage[]) => this.zone.run(() => this.recentGlobal$.next(msgs)));
    this.connection.on('UnreadCountUpdated',   (count: number)             => this.zone.run(() => this.unreadCount.set(count)));
    this.connection.on('MessagesRead',         (userId: string)            => this.zone.run(() => this.messagesRead$.next(userId)));

    this.connection.on('FriendRequestReceived',  (p: FriendRequestReceivedPayload) => this.zone.run(() => this.friendRequestReceived$.next(p)));
    this.connection.on('FriendRequestAccepted',  (p: FriendAcceptedPayload)        => this.zone.run(() => this.friendRequestAccepted$.next(p)));
    this.connection.on('FriendRequestDeclined',  (id: string)                      => this.zone.run(() => this.friendRequestDeclined$.next(id)));
    this.connection.on('FriendRemoved',          (id: string)                      => this.zone.run(() => this.friendRemoved$.next(id)));
    this.connection.on('FriendCameOnline',       (p: FriendOnlinePayload)          => this.zone.run(() => this.friendCameOnline$.next(p)));
    this.connection.on('FriendWentOffline',      (id: string)                      => this.zone.run(() => this.friendWentOffline$.next(id)));
    this.connection.on('TableInviteReceived',    (p: { fromUserId: string; fromUserName: string; tableId: string }) => this.zone.run(() => this.tableInviteReceived$.next(p)));
    this.connection.on('FriendCreatedTable',     (p: { fromUserId: string; fromUserName: string; tableId: string; tableName: string }) => this.zone.run(() => this.friendCreatedTable$.next(p)));
    this.connection.on('FriendJoinedTable',      (p: { fromUserId: string; fromUserName: string; tableId: string; tableName: string }) => this.zone.run(() => this.friendJoinedTable$.next(p)));

    this.connection.onreconnecting(() => this.zone.run(() => {
      this.connected$.next(false);
      this.connected.set(false);
      this.toast.error('Изгубена връзка с чат сървъра. Опит за повторно свързване…');
    }));

    this.connection.onreconnected(() => this.zone.run(() => {
      this.connected$.next(true);
      this.connected.set(true);
      this.toast.success('Чат връзката е възстановена.');
      void this.rejoinAfterReconnect();
    }));

    this.connection.onclose(() => this.zone.run(() => {
      this.connected$.next(false);
      this.connected.set(false);
      if (!this._stopping) {
        this.toast.error('Чат връзката е прекъсната.');
      }
    }));

    await this.connection.start();
    this.connected$.next(true);
    this.connected.set(true);
  }

  async disconnect(): Promise<void> {
    this._stopping = true;
    await this.connection?.stop();
    this.connected$.next(false);
    this.connected.set(false);
  }

  async joinGlobal(): Promise<void> {
    this.inGlobal.set(true);
    await this.ensureConnected();
    await this.connection!.invoke('JoinGlobal');
  }

  async leaveGlobal(): Promise<void> {
    this.inGlobal.set(false);
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('LeaveGlobal');
  }

  async sendGlobal(content: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('SendGlobal', content);
  }

  /** Rejects when the server refuses (only the table's players and approved kibitzers may join). */
  async joinTable(tableId: string): Promise<void> {
    this.tableChatId.set(tableId);
    try {
      await this.ensureConnected();
      await this.connection!.invoke('JoinTable', tableId);
    } catch (err) {
      if (this.tableChatId() === tableId) this.tableChatId.set(null);
      throw err;
    }
  }

  async leaveTable(tableId: string): Promise<void> {
    if (this.tableChatId() === tableId) this.tableChatId.set(null);
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('LeaveTable', tableId);
  }

  async sendToTable(tableId: string, content: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('SendToTable', tableId, content);
  }

  async sendDirect(toUserId: string, content: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('SendDirect', toUserId, content);
  }

  async loadDirectHistory(withUserId: string, cursorSentAt?: string, cursorId?: string, limit = 30): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('LoadDirectHistory', withUserId, cursorSentAt ?? null, cursorId ?? null, limit);
  }

  clearUnread(): void {
    this.unreadCount.set(0);
  }

  markGlobalAsRead(): void {
    this.globalUnread.set(0);
  }

  markTableAsRead(): void {
    this.tableUnread.set(0);
  }

  async sendFriendRequest(targetUserId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('SendFriendRequest', targetUserId);
  }

  async acceptFriendRequest(requestId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('AcceptFriendRequest', requestId);
  }

  async declineFriendRequest(requestId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('DeclineFriendRequest', requestId);
  }

  async removeFriend(friendId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('RemoveFriend', friendId);
  }

  async inviteToTable(friendId: string, tableId: string): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('InviteToTable', friendId, tableId);
  }

  async notifyFriendCreatedTable(tableId: string, tableName: string, excludePlayerIds: string[] = []): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('NotifyFriendCreatedTable', tableId, tableName, excludePlayerIds);
  }

  async notifyFriendJoinedTable(tableId: string, tableName: string, excludePlayerIds: string[] = []): Promise<void> {
    await this.ensureConnected();
    await this.connection!.invoke('NotifyFriendJoinedTable', tableId, tableName, excludePlayerIds);
  }

  /**
   * A reconnect gets a new connection id that the server has in no group, so the groups this
   * client wants are joined again. JoinGlobal also re-sends the recent global history
   * (RecentGlobalMessages), which brings back what was posted during the outage. Chat is
   * non-critical: a failed rejoin is logged and swallowed, and never navigates.
   */
  private async rejoinAfterReconnect(): Promise<void> {
    if (this.inGlobal()) await this.invokeQuietly('JoinGlobal');
    const tableId = this.tableChatId();
    // The table chat can refuse now (e.g. the seat was released during a long outage): then
    // this client is no longer in it, with no toast — the game side already tells the player.
    if (tableId && !await this.invokeQuietly('JoinTable', tableId) && this.tableChatId() === tableId)
      this.tableChatId.set(null);
  }

  /** Returns whether the call succeeded. */
  private async invokeQuietly(method: string, ...args: unknown[]): Promise<boolean> {
    try {
      await this.connection!.invoke(method, ...args);
      return true;
    } catch (err) {
      console.warn(`Chat: ${method} after reconnect failed`, err);
      return false;
    }
  }

  private async ensureConnected(): Promise<void> {
    if (this.connection?.state !== signalR.HubConnectionState.Connected) {
      await this.connect();
    }
  }

  ngOnDestroy(): void {
    this._stopping = true;
    this.connection?.stop();
  }
}

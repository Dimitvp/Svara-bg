import {
  Component, DestroyRef, OnInit, OnDestroy,
  ViewChild, ElementRef, HostListener,
  Injector, afterNextRender, inject, signal, computed,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subject, Subscription, of } from 'rxjs';
import {
  catchError, debounceTime, distinctUntilChanged,
  filter, finalize, switchMap,
} from 'rxjs';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { AuthService } from '../auth/auth.service';
import { ChatHubService } from '../services/chat-hub.service';
import { ChatApiService } from '../services/chat-api.service';
import { ToastService } from '../shared/services/toast.service';
import { ConversationSummary, DirectMessageDto, UserSearchResult } from '../shared/models/chat.models';
import { EmojiPickerComponent } from '../chat/emoji-picker/emoji-picker';

interface ConversationThread {
  otherUserId: string;
  otherUserName: string;
  messages: DirectMessageDto[];
  nextCursor: string | null;
  unreadCount: number;
}

@Component({
  selector: 'app-messages',
  imports:  [NavbarComponent, FormsModule, EmojiPickerComponent, DatePipe],
  templateUrl: './messages.html',
  styleUrl:    './messages.scss',
})
export class MessagesComponent implements OnInit, OnDestroy {
  @ViewChild('msgThread')    msgThreadRef?:   ElementRef<HTMLDivElement>;
  @ViewChild('emojiWrapper') emojiWrapperRef?: ElementRef<HTMLElement>;
  @ViewChild('draftInput')   draftInputRef?: ElementRef<HTMLTextAreaElement>;

  readonly auth    = inject(AuthService);
  readonly chatHub = inject(ChatHubService);
  private readonly api   = inject(ChatApiService);
  private readonly toast = inject(ToastService);

  readonly conversations    = signal<ConversationSummary[]>([]);
  readonly activeUserId     = signal<string | null>(null);
  readonly thread           = signal<ConversationThread | null>(null);
  readonly draft            = signal('');
  readonly isSending        = signal(false);
  readonly isLoadingHistory = signal(false);
  readonly isBlocking       = signal(false);
  readonly showEmojiPicker  = signal(false);
  readonly reportTarget     = signal<DirectMessageDto | null>(null);
  readonly reportReason     = signal('');
  readonly isReporting      = signal(false);

  // New conversation search
  readonly showNewConversation = signal(false);
  readonly searchQuery         = signal('');
  readonly searchResults       = signal<UserSearchResult[]>([]);
  readonly searchLoading       = signal(false);
  readonly searchError         = signal<string | null>(null);

  readonly activeConversation = computed(() => {
    const id = this.activeUserId();
    return this.conversations().find(c => c.otherUserId === id) ?? null;
  });

  private readonly destroyRef = inject(DestroyRef);
  private readonly searchSubject = new Subject<string>();
  private subs: Subscription[] = [];
  private readonly injector = inject(Injector);

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (this.showEmojiPicker() && !this.emojiWrapperRef?.nativeElement.contains(event.target as Node)) {
      this.showEmojiPicker.set(false);
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.showEmojiPicker.set(false);
  }

  ngOnInit(): void {
    this.loadConversations();
    this.chatHub.connect().catch(() => {});

    // Debounced user search — 300ms, min 2 chars, cancels in-flight on new input
    this.searchSubject.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      filter(q => q.length >= 2),
      switchMap(q => {
        this.searchLoading.set(true);
        this.searchError.set(null);
        return this.api.searchUsers(q).pipe(
          catchError(() => {
            this.searchError.set('Грешка при търсене.');
            return of({ users: [] });
          }),
          finalize(() => this.searchLoading.set(false)),
        );
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(result => {
      this.searchResults.set(result.users);
    });

    this.subs.push(
      this.chatHub.directMessage$.subscribe(msg => {
        const myId = this.auth.playerId();
        const otherUserId = msg.fromUserId === myId ? msg.toUserId : msg.fromUserId;

        if (otherUserId === this.activeUserId()) {
          this.thread.update(t => t
            ? { ...t, messages: [...t.messages, msg] }
            : null);
          this.scrollToBottomAfterRender();

          if (msg.fromUserId !== myId) {
            this.api.markRead(otherUserId).then(r => {
              this.chatHub.unreadCount.set(r.remainingUnreadCount);
            }).catch(() => {});
          }
        }

        this.loadConversations();
      }),

      this.chatHub.directHistory$.subscribe(page => {
        // The first page opens the conversation at its newest message; older pages (loadMore) keep
        // the reader where they are.
        const isFirstPage = (this.thread()?.messages.length ?? 0) === 0;
        this.thread.update(t => {
          if (!t) return t;
          return {
            ...t,
            messages: [...page.messages, ...t.messages],
            nextCursor: page.nextCursor,
          };
        });
        this.isLoadingHistory.set(false);
        if (isFirstPage) this.scrollToBottomAfterRender();
      }),

      this.chatHub.messagesRead$.subscribe(() => {
        this.loadConversations();
      }),
    );
  }

  ngOnDestroy(): void {
    this.subs.forEach(s => s.unsubscribe());
  }

  async loadConversations(): Promise<void> {
    try {
      const list = await this.api.getConversations();
      this.conversations.set(list);
    } catch {
      // Non-fatal — conversations may be empty on first visit
    }
  }

  async openConversation(otherUserId: string, otherUserName: string): Promise<void> {
    this.activeUserId.set(otherUserId);
    this.thread.set({ otherUserId, otherUserName, messages: [], nextCursor: null, unreadCount: 0 });
    this.draft.set('');
    this.showEmojiPicker.set(false);

    await this.chatHub.connect();
    await this.chatHub.loadDirectHistory(otherUserId);

    try {
      const r = await this.api.markRead(otherUserId);
      this.chatHub.unreadCount.set(r.remainingUnreadCount);
      this.conversations.update(list =>
        list.map(c => c.otherUserId === otherUserId ? { ...c, unreadCount: 0 } : c)
      );
    } catch {
      // Non-fatal
    }
  }

  async loadMore(): Promise<void> {
    const t = this.thread();
    if (!t?.nextCursor || this.isLoadingHistory()) return;

    this.isLoadingHistory.set(true);
    try {
      const decoded = atob(t.nextCursor);
      const [sentAt, id] = decoded.split('|');
      await this.chatHub.loadDirectHistory(t.otherUserId, sentAt, id);
    } catch {
      this.isLoadingHistory.set(false);
    }
  }

  toggleEmojiPicker(event: MouseEvent): void {
    event.stopPropagation();
    this.showEmojiPicker.update(v => !v);
  }

  onEmojiSelected(emoji: string): void {
    this.draft.update(d => d + emoji);
    this.showEmojiPicker.set(false);
    this.draftInputRef?.nativeElement.focus();
  }

  async send(): Promise<void> {
    const content = this.draft().trim();
    const t = this.thread();
    if (!content || !t || this.isSending()) return;

    this.isSending.set(true);
    try {
      await this.chatHub.sendDirect(t.otherUserId, content);
      this.draft.set('');
      this.scrollToBottomAfterRender();
    } catch {
      this.toast.error('Грешка при изпращане.');
    } finally {
      this.isSending.set(false);
    }
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      this.send();
    }
  }

  async blockConversationPartner(): Promise<void> {
    const t = this.thread();
    if (!t || this.isBlocking()) return;

    this.isBlocking.set(true);
    try {
      await this.api.blockUser(t.otherUserId);
      this.toast.success(`${t.otherUserName} е блокиран.`);
      this.conversations.update(list => list.filter(c => c.otherUserId !== t.otherUserId));
      this.thread.set(null);
      this.activeUserId.set(null);
    } catch {
      this.toast.error('Грешка при блокиране.');
    } finally {
      this.isBlocking.set(false);
    }
  }

  openReport(msg: DirectMessageDto): void {
    this.reportTarget.set(msg);
    this.reportReason.set('');
  }

  cancelReport(): void {
    this.reportTarget.set(null);
  }

  async submitReport(): Promise<void> {
    const target = this.reportTarget();
    const reason = this.reportReason().trim();
    if (!target || !reason || this.isReporting()) return;

    this.isReporting.set(true);
    try {
      await this.api.reportMessage(target.messageId, reason);
      this.toast.success('Съобщението е докладвано.');
      this.reportTarget.set(null);
    } catch {
      this.toast.error('Грешка при докладване.');
    } finally {
      this.isReporting.set(false);
    }
  }

  onSearchInput(query: string): void {
    this.searchQuery.set(query);
    if (query.length < 2) {
      this.searchResults.set([]);
      return;
    }
    this.searchSubject.next(query);
  }

  startConversationWith(user: UserSearchResult): void {
    this.showNewConversation.set(false);
    this.searchQuery.set('');
    this.searchResults.set([]);

    const existing = this.conversations().find(c => c.otherUserId === user.userId);
    if (existing) {
      this.openConversation(existing.otherUserId, existing.otherUserName);
    } else {
      const temp: ConversationSummary = {
        otherUserId:   user.userId,
        otherUserName: user.username,
        lastMessage:   '',
        lastMessageAt: new Date().toISOString(),
        unreadCount:   0,
      };
      this.conversations.update(list => [temp, ...list]);
      this.openConversation(temp.otherUserId, temp.otherUserName);
    }
  }

  isOwnMessage(msg: DirectMessageDto): boolean {
    return msg.fromUserId === this.auth.playerId();
  }

  setDraft(value: string): void {
    this.draft.set(value);
  }

  setReportReason(value: string): void {
    this.reportReason.set(value);
  }

  // Scrolls once the pending change is on screen. Not in ngAfterViewChecked: with zoneless,
  // signal-driven change detection only this template is refreshed and that hook never runs.
  private scrollToBottomAfterRender(): void {
    afterNextRender(() => this.scrollToBottom(), { injector: this.injector });
  }

  private scrollToBottom(): void {
    const el = this.msgThreadRef?.nativeElement;
    if (el) el.scrollTop = el.scrollHeight;
  }
}

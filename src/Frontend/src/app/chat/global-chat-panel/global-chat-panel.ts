import {
  Component, OnInit, OnDestroy,
  ViewChild, ElementRef, HostListener, Output, EventEmitter,
  Injector, afterNextRender, inject, signal,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../auth/auth.service';
import { ChatHubService } from '../../services/chat-hub.service';
import { ChatApiService } from '../../services/chat-api.service';
import { ToastService } from '../../shared/services/toast.service';
import { PlayerCardService } from '../../services/player-card.service';
import { GlobalChatMessage } from '../../shared/models/chat.models';
import { EmojiPickerComponent } from '../emoji-picker/emoji-picker';
import { mergeChatMessages } from '../chat-messages.util';

@Component({
  selector:    'app-global-chat-panel',
  imports:     [FormsModule, EmojiPickerComponent, DatePipe, RouterLink],
  templateUrl: './global-chat-panel.html',
  styleUrl:    './global-chat-panel.scss',
})
export class GlobalChatPanelComponent implements OnInit, OnDestroy {
  @Output() closeRequested = new EventEmitter<void>();

  @ViewChild('msgList')      msgListRef?:    ElementRef<HTMLDivElement>;
  @ViewChild('emojiWrapper') emojiWrapperRef?: ElementRef<HTMLElement>;
  @ViewChild('draftInput')   draftInputRef?: ElementRef<HTMLTextAreaElement>;

  readonly auth    = inject(AuthService);
  readonly chatHub = inject(ChatHubService);
  private readonly api        = inject(ChatApiService);
  private readonly toast      = inject(ToastService);
  private readonly playerCard = inject(PlayerCardService);

  readonly messages                = signal<GlobalChatMessage[]>([]);
  readonly draft                   = signal('');
  readonly isSending               = signal(false);
  readonly showEmojiPicker         = signal(false);
  readonly reportTarget            = signal<GlobalChatMessage | null>(null);
  readonly reportReason            = signal('');
  readonly isReporting             = signal(false);
  readonly pickerLeft              = signal(0);
  readonly pickerBottom            = signal(0);
  readonly newMessagesWhileScrolled = signal(0);
  readonly isScrolledToBottom      = signal(true);

  private subs: Subscription[] = [];
  private readonly injector = inject(Injector);

  openCard(msg: GlobalChatMessage, event: MouseEvent): void {
    if (msg.senderId === this.auth.playerId()) return;
    event.stopPropagation();
    this.playerCard.open(msg.senderId, event.clientX, event.clientY);
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (this.showEmojiPicker() && !this.emojiWrapperRef?.nativeElement.contains(event.target as Node)) {
      this.showEmojiPicker.set(false);
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.showEmojiPicker()) {
      this.showEmojiPicker.set(false);
    } else {
      this.closeRequested.emit();
    }
  }

  ngOnInit(): void {
    // Panel just mounted (opened) — reset global unread counter
    this.chatHub.markGlobalAsRead();
    this.chatHub.joinGlobal().catch(() => {});

    this.subs.push(
      this.chatHub.recentGlobal$.subscribe(msgs => {
        this.messages.update(prev => mergeChatMessages(prev, msgs));
        this.scrollToBottomAfterRender('instant'); // the history: open at the newest, no ride through it
      }),
      this.chatHub.globalMessage$.subscribe(msg => {
        this.messages.update(prev => mergeChatMessages(prev, [msg]));
        // Panel is visible — reset the counter that was just incremented in the service
        this.chatHub.markGlobalAsRead();
        if (this.isScrolledToBottom()) {
          this.scrollToBottomAfterRender();
          this.newMessagesWhileScrolled.set(0);
        } else {
          this.newMessagesWhileScrolled.update(n => n + 1);
        }
      }),
    );
  }

  ngOnDestroy(): void {
    this.subs.forEach(s => s.unsubscribe());
    this.chatHub.leaveGlobal();
  }

  toggleEmojiPicker(event: MouseEvent): void {
    event.stopPropagation();
    if (!this.showEmojiPicker() && this.emojiWrapperRef) {
      const rect = this.emojiWrapperRef.nativeElement.getBoundingClientRect();
      const W = 280;
      let left = rect.left;
      if (left + W > window.innerWidth - 8) left = Math.max(8, window.innerWidth - W - 8);
      this.pickerLeft.set(left);
      this.pickerBottom.set(window.innerHeight - rect.top + 8);
    }
    this.showEmojiPicker.update(v => !v);
  }

  onEmojiSelected(emoji: string): void {
    this.draft.update(d => d + emoji);
    this.showEmojiPicker.set(false);
    this.draftInputRef?.nativeElement.focus();
  }

  async send(): Promise<void> {
    const content = this.draft().trim();
    if (!content || this.isSending() || this.auth.isGuest()) return;

    this.isSending.set(true);
    try {
      await this.chatHub.sendGlobal(content);
      this.draft.set('');
    } catch {
      this.toast.error('Грешка при изпращане на съобщението.');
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

  openReport(msg: GlobalChatMessage): void {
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

  setDraft(value: string): void {
    this.draft.set(value);
  }

  setReportReason(value: string): void {
    this.reportReason.set(value);
  }

  onScroll(event: Event): void {
    const el = event.target as HTMLElement;
    const atBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 50;
    this.isScrolledToBottom.set(atBottom);
    if (atBottom) {
      this.newMessagesWhileScrolled.set(0);
    }
  }

  // Scrolls once the pending change is on screen. Not in ngAfterViewChecked: with zoneless,
  // signal-driven change detection only this template is refreshed and that hook never runs.
  private scrollToBottomAfterRender(behavior: ScrollBehavior = 'smooth'): void {
    afterNextRender(() => this.scrollToBottom(behavior), { injector: this.injector });
  }

  scrollToBottom(behavior: ScrollBehavior = 'smooth'): void {
    const el = this.msgListRef?.nativeElement;
    if (el) {
      el.scrollTo({ top: el.scrollHeight, behavior });
      this.isScrolledToBottom.set(true);
      this.newMessagesWhileScrolled.set(0);
    }
  }
}

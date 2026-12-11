import {
  Component, Input, OnInit, OnDestroy,
  ViewChild, ElementRef, HostListener,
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
import { SoundService } from '../../shared/services/sound.service';
import { GlobalChatMessage } from '../../shared/models/chat.models';
import { EmojiPickerComponent } from '../emoji-picker/emoji-picker';

@Component({
  selector:    'app-table-chat-panel',
  imports:     [FormsModule, EmojiPickerComponent, DatePipe, RouterLink],
  templateUrl: './table-chat-panel.html',
  styleUrl:    './table-chat-panel.scss',
})
export class TableChatPanelComponent implements OnInit, OnDestroy {
  @Input({ required: true }) tableId!: string;
  @ViewChild('msgList')      msgListRef?:    ElementRef<HTMLDivElement>;
  @ViewChild('emojiWrapper') emojiWrapperRef?: ElementRef<HTMLElement>;
  @ViewChild('draftInput')   draftInputRef?: ElementRef<HTMLTextAreaElement>;

  readonly auth    = inject(AuthService);
  readonly chatHub = inject(ChatHubService);
  private readonly api   = inject(ChatApiService);
  private readonly toast = inject(ToastService);
  private readonly sound = inject(SoundService);

  readonly isOpen          = signal(false);
  readonly messages        = signal<GlobalChatMessage[]>([]);
  readonly draft           = signal('');
  readonly isSending       = signal(false);
  readonly showEmojiPicker = signal(false);
  readonly reportTarget    = signal<GlobalChatMessage | null>(null);
  readonly reportReason    = signal('');
  readonly isReporting     = signal(false);
  /** The server refused this user the table's chat (not a player or an approved kibitzer). */
  readonly accessDenied    = signal(false);

  private subs: Subscription[] = [];
  private readonly injector = inject(Injector);

  /** Membership lives in ChatHubService (it restores it after a reconnect). */
  private get joined(): boolean {
    return this.chatHub.tableChatId() === this.tableId;
  }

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
    this.subs.push(
      this.chatHub.tableMessage$.subscribe(msg => {
        this.messages.update(prev => [...prev, msg]);
        if (msg.senderId !== this.auth.playerId()) this.sound.play('chat');
        if (this.isOpen()) {
          // Chat visible — reset the counter incremented by the service
          this.chatHub.markTableAsRead();
          this.scrollToBottomAfterRender();
        }
        // When closed: counter remains incremented (badge shown on toggle button)
      }),
    );
  }

  ngOnDestroy(): void {
    this.subs.forEach(s => s.unsubscribe());
    // Unconditional: in the kibik grid another panel may have become the service's current
    // table chat, and this panel's group must still be left (a no-op if it never joined).
    this.chatHub.leaveTable(this.tableId).catch(() => {});
    this.chatHub.markTableAsRead();
  }

  async toggle(): Promise<void> {
    if (this.isOpen()) {
      this.isOpen.set(false);
      this.showEmojiPicker.set(false);
    } else {
      this.isOpen.set(true);
      this.chatHub.markTableAsRead();
      this.scrollToBottomAfterRender('instant'); // opening: straight to the newest
      if (!this.joined) {
        try {
          await this.chatHub.joinTable(this.tableId);
          this.accessDenied.set(false);
        } catch {
          this.accessDenied.set(true);
        }
      }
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
    if (!content || this.isSending() || this.auth.isGuest()) return;

    this.isSending.set(true);
    try {
      await this.chatHub.sendToTable(this.tableId, content);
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

  // Scrolls once the pending change is on screen. Not in ngAfterViewChecked: with zoneless,
  // signal-driven change detection only this template is refreshed and that hook never runs.
  private scrollToBottomAfterRender(behavior: ScrollBehavior = 'smooth'): void {
    afterNextRender(() => this.scrollToBottom(behavior), { injector: this.injector });
  }

  private scrollToBottom(behavior: ScrollBehavior): void {
    const el = this.msgListRef?.nativeElement;
    el?.scrollTo({ top: el.scrollHeight, behavior });
  }
}

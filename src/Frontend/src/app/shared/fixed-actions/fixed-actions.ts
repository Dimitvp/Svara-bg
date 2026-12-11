import { Component, HostListener, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import { GlobalChatPanelComponent } from '../../chat/global-chat-panel/global-chat-panel';
import { ChatHubService } from '../../services/chat-hub.service';
import { GlobalChatPanelService } from '../services/global-chat-panel.service';
import { ViewportService } from '../services/viewport.service';

@Component({
  selector: 'app-fixed-actions',
  standalone: true,
  imports: [GlobalChatPanelComponent],
  templateUrl: './fixed-actions.html',
  styleUrl: './fixed-actions.scss',
})
export class FixedActionsComponent {
  private readonly router   = inject(Router);
  private readonly viewport = inject(ViewportService);
  readonly chatHub          = inject(ChatHubService);
  readonly chatPanel        = inject(GlobalChatPanelService);

  readonly showScrollTop = signal(false);
  readonly totalUnread   = computed(() => this.chatHub.unreadCount() + this.chatHub.globalUnread());

  private readonly url = toSignal(
    this.router.events.pipe(
      filter(e => e instanceof NavigationEnd),
      map((e: NavigationEnd) => e.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  readonly hidden = computed(() => this.url().startsWith('/messages'));

  // A portrait phone at the table has no room for a floating button over the seats; the
  // table's menu opens the global chat there instead.
  readonly fabHidden = computed(() => this.url().startsWith('/table/') && this.viewport.isPhonePortrait());

  @HostListener('window:scroll')
  onScroll(): void {
    this.showScrollTop.set(window.scrollY > 400);
  }

  scrollToTop(): void {
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }
}

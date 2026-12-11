import { Injectable, inject, signal } from '@angular/core';
import { ChatHubService } from '../../services/chat-hub.service';

/**
 * Whether the global chat panel is open. It lives beside the app-wide chat button, but other
 * places open it too (the table's phone menu, where that button is hidden).
 */
@Injectable({ providedIn: 'root' })
export class GlobalChatPanelService {
  private readonly chatHub = inject(ChatHubService);

  private readonly _open = signal(false);
  readonly open = this._open.asReadonly();

  toggle(): void {
    if (this._open()) this.close();
    else              this.show();
  }

  show(): void {
    this._open.set(true);
    this.chatHub.markGlobalAsRead();
  }

  close(): void {
    this._open.set(false);
  }
}

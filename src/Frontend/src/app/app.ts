import { Component, HostListener, inject, OnInit } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ToastComponent } from './shared/components/toast/toast.component';
import { FixedActionsComponent } from './shared/fixed-actions/fixed-actions';
import { PlayerCardComponent } from './shared/components/player-card/player-card';
import { TableInviteModalComponent } from './shared/components/table-invite-modal/table-invite-modal';
import { AuthService } from './auth/auth.service';
import { ChatHubService } from './services/chat-hub.service';
import { PlayerCardService } from './services/player-card.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, ToastComponent, FixedActionsComponent, PlayerCardComponent, TableInviteModalComponent],
  template: '<router-outlet /><app-toast /><app-fixed-actions /><app-player-card /><app-table-invite-modal />',
  styles: [':host { display: block; min-height: 100dvh; }'],
})
export class App implements OnInit {
  private readonly auth       = inject(AuthService);
  private readonly chatHub    = inject(ChatHubService);
  private readonly playerCard = inject(PlayerCardService);

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.playerCard.close();
  }

  ngOnInit(): void {
    this.auth.ready.then(() => {
      if (this.auth.isAuthenticated()) {
        this.chatHub.connect().catch(() => {});
      }
    });
  }
}

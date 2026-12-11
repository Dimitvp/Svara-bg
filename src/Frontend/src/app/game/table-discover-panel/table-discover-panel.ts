import { Component, Input, OnInit, OnDestroy,
         HostListener, inject, signal, NgZone, computed } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { GameService } from '../../services/game.service';
import { GameHubService } from '../../services/game-hub.service';
import { FriendsService } from '../../services/friends.service';
import { ChatHubService } from '../../services/chat-hub.service';
import { DiscoverTableEntry, DiscoverTablePlayer } from '../../shared/models/table.model';

@Component({
  selector: 'app-table-discover-panel',
  imports: [DecimalPipe],
  templateUrl: './table-discover-panel.html',
  styleUrl: './table-discover-panel.scss',
})
export class TableDiscoverPanelComponent implements OnInit, OnDestroy {
  @Input() excludeTableId = '';
  /** Laid out where it is placed (e.g. in the phone menu), always open, instead of floating at the side. */
  @Input() inline = false;

  private readonly gameService = inject(GameService);
  private readonly hub         = inject(GameHubService);
  private readonly router      = inject(Router);
  private readonly zone        = inject(NgZone);
  private readonly friends     = inject(FriendsService);
  private readonly chatHub     = inject(ChatHubService);

  readonly tables          = signal<DiscoverTableEntry[]>([]);
  readonly loading         = signal(true);
  readonly collapsed       = signal(false);
  readonly expandedTableId = signal<string | null>(null);

  readonly friendIdSet = computed(() => new Set(this.friends.friends().map(f => f.friendId)));

  private overlayEl: HTMLDivElement | null = null;
  private hubSub?: Subscription;

  ngOnInit(): void {
    this.collapsed.set(!this.inline && window.innerWidth < 900);
    this.load();
    this.hubSub = this.hub.publicTablesUpdated$.subscribe(() => this.load());
  }

  ngOnDestroy(): void {
    this.hubSub?.unsubscribe();
    this.removeOverlay();
  }

  @HostListener('window:resize')
  onResize(): void {
    this.collapsed.set(!this.inline && window.innerWidth < 900);
    this.removeOverlay();
    this.expandedTableId.set(null);
  }

  @HostListener('document:click')
  onDocumentClick(): void {
    this.expandedTableId.set(null);
    this.removeOverlay();
  }

  private load(): void {
    this.gameService.discoverTables(this.excludeTableId).subscribe({
      next:  tables => { this.tables.set(tables); this.loading.set(false); },
      error: ()     => this.loading.set(false),
    });
  }

  tableHasFriend(table: DiscoverTableEntry): boolean {
    const friendIds = this.friendIdSet();
    return table.players.some(p => friendIds.has(p.playerId));
  }

  tableFriendCount(table: DiscoverTableEntry): number {
    const friendIds = this.friendIdSet();
    return table.players.filter(p => friendIds.has(p.playerId)).length;
  }

  tableNonFriendCount(table: DiscoverTableEntry): number {
    const friendIds = this.friendIdSet();
    return table.players.filter(p => !friendIds.has(p.playerId)).length;
  }

  togglePlayers(event: MouseEvent, tableId: string): void {
    event.stopPropagation();

    if (this.expandedTableId() === tableId) {
      this.expandedTableId.set(null);
      this.removeOverlay();
      return;
    }

    this.expandedTableId.set(tableId);
    const btn   = event.currentTarget as HTMLElement;
    const rect  = btn.getBoundingClientRect();
    const table = this.tables().find(t => t.tableId === tableId);
    if (!table) return;

    this.showOverlay(table.players, rect);
  }

  private showOverlay(players: DiscoverTablePlayer[], anchorRect: DOMRect): void {
    this.removeOverlay();

    const friendIds = this.friendIdSet();
    const myTableId = this.hub.seatedTableId();

    const div = document.createElement('div');
    div.className = 'svara-players-overlay';

    const header = document.createElement('div');
    header.className = 'svara-players-overlay__header';
    header.textContent = 'ИГРАЧИ';
    div.appendChild(header);

    for (const player of players) {
      const isFriend = friendIds.has(player.playerId);
      const row = document.createElement('div');
      row.className = 'svara-players-overlay__row';

      const nameEl = document.createElement('span');
      nameEl.className = 'svara-players-overlay__name';
      nameEl.textContent = this.escapeHtml(player.displayName);
      row.appendChild(nameEl);

      if (player.isBot) {
        const bot = document.createElement('span');
        bot.className = 'svara-players-overlay__bot';
        bot.textContent = 'БОТ';
        row.appendChild(bot);
      }

      if (isFriend) {
        const heart = document.createElement('span');
        heart.className = 'svara-players-overlay__friend';
        heart.textContent = '❤️';
        heart.title = 'Приятел';
        row.appendChild(heart);

        if (myTableId) {
          const btn = document.createElement('button');
          btn.className = 'svara-players-overlay__invite';
          btn.textContent = 'Покани';
          btn.addEventListener('click', (e) => {
            e.stopPropagation();
            this.chatHub.inviteToTable(player.playerId, myTableId).catch(() => {});
            btn.textContent = '✓';
            btn.disabled = true;
          });
          row.appendChild(btn);
        }
      }

      div.appendChild(row);
    }

    div.style.cssText = `
      position: fixed;
      top: ${anchorRect.top}px;
      left: ${anchorRect.right + 10}px;
      z-index: 99999;
    `;

    document.body.appendChild(div);
    this.overlayEl = div;
  }

  private removeOverlay(): void {
    if (this.overlayEl) {
      this.overlayEl.remove();
      this.overlayEl = null;
    }
  }

  private escapeHtml(s: string): string {
    return s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  }

  navigateTo(tableId: string): void {
    this.router.navigate(['/table', tableId]);
  }
}

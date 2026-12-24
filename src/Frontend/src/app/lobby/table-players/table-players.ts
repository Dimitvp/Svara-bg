import { Component, input, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { TableSummaryPlayer } from '../../shared/models/table.model';
import { avatarPositionStyle } from '../../shared/utils/avatar.util';

/** Diameter of the avatar circle in px — keep in step with `.tp__avatar`. */
const AVATAR_SIZE = 32;

/** Who sits at a lobby table: avatar, name and the chips each has in front of them. */
@Component({
  selector: 'app-table-players',
  imports: [DecimalPipe],
  templateUrl: './table-players.html',
  styleUrl: './table-players.scss',
})
export class TablePlayersComponent {
  readonly players = input.required<TableSummaryPlayer[]>();
  readonly myId    = input<string | null>(null);

  /** Avatars that did not load; their players fall back to initials. */
  private readonly brokenAvatars = signal<ReadonlySet<string>>(new Set());

  avatarOf(player: TableSummaryPlayer): string | null {
    return player.avatarUrl && !this.brokenAvatars().has(player.avatarUrl) ? player.avatarUrl : null;
  }

  avatarStyle(player: TableSummaryPlayer): Record<string, string> {
    return avatarPositionStyle(AVATAR_SIZE, player.avatarOffsetX, player.avatarOffsetY, player.avatarZoom);
  }

  initials(player: TableSummaryPlayer): string {
    return player.displayName.trim().slice(0, 2).toUpperCase();
  }

  onAvatarError(url: string): void {
    this.brokenAvatars.update(broken => new Set(broken).add(url));
  }
}

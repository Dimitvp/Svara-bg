import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PlayerEntry } from '../../shared/models/player.models';
import { extractErrorMessage } from '../../shared/utils/error-message';
import { PlayersService } from '../players.service';

const PAGE_SIZE = 20;

@Component({
  selector: 'app-player-list',
  imports: [FormsModule, RouterLink],
  templateUrl: './player-list.html',
  styleUrl: './player-list.scss',
})
export class PlayerList implements OnInit {
  private readonly service = inject(PlayersService);

  readonly players = signal<PlayerEntry[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly search = signal('');
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly pageSize = PAGE_SIZE;

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.service.list(this.page(), PAGE_SIZE, this.search());
      this.players.set(result.items);
      this.total.set(result.total);
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно зареждане на потребителите.'));
    } finally {
      this.loading.set(false);
    }
  }

  async onSearchSubmit(): Promise<void> {
    this.page.set(1);
    await this.load();
  }

  async nextPage(): Promise<void> {
    if (this.page() * this.pageSize >= this.total()) return;
    this.page.update((p) => p + 1);
    await this.load();
  }

  async prevPage(): Promise<void> {
    if (this.page() <= 1) return;
    this.page.update((p) => p - 1);
    await this.load();
  }
}

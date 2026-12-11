import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { PlayerDetail as PlayerDetailModel } from '../../shared/models/player.models';
import { extractErrorMessage } from '../../shared/utils/error-message';
import { PlayersService } from '../players.service';

@Component({
  selector: 'app-player-detail',
  imports: [FormsModule, DatePipe],
  templateUrl: './player-detail.html',
  styleUrl: './player-detail.scss',
})
export class PlayerDetail implements OnInit {
  private readonly service = inject(PlayersService);

  readonly id = input.required<string>();

  readonly player = signal<PlayerDetailModel | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);

  readonly banDurationDays = signal<number | null>(null);
  readonly banReason = signal('');
  readonly unbanReason = signal('');
  readonly chipDelta = signal(0);
  readonly chipReason = signal('');
  readonly busy = signal(false);

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.player.set(await this.service.get(this.id()));
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно зареждане на потребителя.'));
    } finally {
      this.loading.set(false);
    }
  }

  async submitBan(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      await this.service.requestBan(this.id(), this.banDurationDays(), this.banReason());
      this.notice.set('Заявка за бан е създадена — чака одобрение от втори admin.');
      this.banReason.set('');
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешна заявка за бан.'));
    } finally {
      this.busy.set(false);
    }
  }

  async submitUnban(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      await this.service.requestUnban(this.id(), this.unbanReason());
      this.notice.set('Заявка за анбан е създадена — чака одобрение от втори admin.');
      this.unbanReason.set('');
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешна заявка за анбан.'));
    } finally {
      this.busy.set(false);
    }
  }

  async submitChipAdjustment(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const dualControlRequest = await this.service.adjustChips(
        this.id(),
        this.chipDelta(),
        this.chipReason(),
      );
      if (dualControlRequest) {
        this.notice.set('Сумата е над прага (50 000) — заявката чака одобрение от втори admin.');
      } else {
        this.notice.set('Стотинките са коригирани.');
        await this.load();
      }
      this.chipDelta.set(0);
      this.chipReason.set('');
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешна корекция.'));
    } finally {
      this.busy.set(false);
    }
  }
}

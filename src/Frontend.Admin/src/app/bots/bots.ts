import { DatePipe } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { BotTableSetting } from '../shared/models/bot.models';
import { extractErrorMessage } from '../shared/utils/error-message';
import { BotsService } from './bots.service';

// Svara.Bots reports every 5 s; a minute of silence means it is down or cannot reach the panel.
const STALE_AFTER_MS = 60_000;
const REFRESH_MS = 10_000;

/**
 * House bots per table: who sits there now, and how many bots may (0 = off). The bots apply a
 * change within about 5 s and leave only between hands. Changes go to the audit log.
 */
@Component({
  selector: 'app-bots',
  imports: [DatePipe],
  templateUrl: './bots.html',
  styleUrl: './bots.scss',
})
export class Bots implements OnInit, OnDestroy {
  private readonly service = inject(BotsService);
  private timer: ReturnType<typeof setInterval> | null = null;

  readonly tables = signal<BotTableSetting[]>([]);
  readonly loading = signal(false);
  readonly saving = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly now = signal(Date.now());

  /** Newest report from Svara.Bots, or null if it never reported. */
  readonly lastReport = computed(() => {
    const times = this.tables().map((t) => Date.parse(t.lastReportAt));
    return times.length ? Math.max(...times) : null;
  });
  readonly stale = computed(() => {
    const last = this.lastReport();
    return last !== null && this.now() - last > STALE_AFTER_MS;
  });
  readonly allOff = computed(() => this.tables().every((t) => t.maxBots === 0));
  readonly allOn = computed(() => this.tables().every((t) => t.maxBots === t.capacity));

  async ngOnInit(): Promise<void> {
    await this.load();
    this.timer = setInterval(() => void this.load(false), REFRESH_MS);
  }

  ngOnDestroy(): void {
    if (this.timer) clearInterval(this.timer);
  }

  async load(showSpinner = true): Promise<void> {
    if (showSpinner) this.loading.set(true);
    try {
      this.tables.set(await this.service.list());
      this.now.set(Date.now());
      this.error.set(null);
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно зареждане на ботовете.'));
    } finally {
      this.loading.set(false);
    }
  }

  options(table: BotTableSetting): number[] {
    return Array.from({ length: table.capacity + 1 }, (_, i) => i);
  }

  async setLimit(table: BotTableSetting, maxBots: number): Promise<void> {
    if (maxBots === table.maxBots) return;
    this.saving.set(table.tableName);
    try {
      await this.service.setLimit(table.tableName, maxBots);
      await this.load(false);
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешна промяна.'));
    } finally {
      this.saving.set(null);
    }
  }

  async setAll(on: boolean): Promise<void> {
    for (const table of this.tables()) await this.setLimit(table, on ? table.capacity : 0);
  }

  onLimitChange(table: BotTableSetting, event: Event): void {
    void this.setLimit(table, Number((event.target as HTMLSelectElement).value));
  }
}

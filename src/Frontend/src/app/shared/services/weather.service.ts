import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { StormPlan, planStorm } from '../weather/storm-plan';
import { Season, seasonAt } from '../weather/season';

export interface ActiveStorm {
  plan: StormPlan;
  /** `performance.now()` when it began, so a scene opened mid-storm joins at the right moment. */
  startedAt: number;
}

const MINUTE_MS = 60_000;
/** The first storm of a visit, then the calm between storms. */
const FIRST_STORM_MS: [number, number] = [1 * MINUTE_MS, 2 * MINUTE_MS];
const BETWEEN_STORMS_MS: [number, number] = [2 * MINUTE_MS, 3 * MINUTE_MS];
/** Set this key in localStorage to see a storm a few seconds after opening a page, then every minute. */
const PREVIEW_KEY = 'storm-preview';
const SEASON_PREVIEW_KEY = 'season-preview';

/**
 * The weather over the квартал: now and then a storm passes. One sky for the whole site, so a
 * storm that started in the lobby is still going when the player sits at a table.
 */
@Injectable({ providedIn: 'root' })
export class WeatherService {
  private readonly _storm = signal<ActiveStorm | null>(null);
  /** The storm in progress, or null in clear weather. */
  readonly storm = this._storm.asReadonly();

  /** The season of this visit, from the player's date (or a previewed one). */
  readonly season: Season = seasonAt(readSeasonPreview() ?? new Date());

  private readonly preview = readPreview();
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    this.scheduleNext(this.preview ? [5_000, 5_000] : FIRST_STORM_MS);
    inject(DestroyRef).onDestroy(() => { if (this.timer !== null) clearTimeout(this.timer); });
  }

  private scheduleNext([min, max]: [number, number]): void {
    this.timer = setTimeout(() => this.begin(), min + Math.random() * (max - min));
  }

  private begin(): void {
    // Nobody to see it: the storm passes unseen, and the next one comes later.
    if (document.hidden) {
      this.scheduleNext(this.calm());
      return;
    }
    const plan = planStorm();
    this._storm.set({ plan, startedAt: performance.now() });
    this.timer = setTimeout(() => {
      this._storm.set(null);
      this.scheduleNext(this.calm());
    }, plan.duration * 1000);
  }

  private calm(): [number, number] {
    return this.preview ? [MINUTE_MS, MINUTE_MS] : BETWEEN_STORMS_MS;
  }
}

/** Seconds since the storm began. */
export function stormElapsed(storm: ActiveStorm): number {
  return Math.max(0, (performance.now() - storm.startedAt) / 1000);
}

/** A date to preview the scenes in another season: `localStorage['season-preview'] = '2026-12-15'`. */
function readSeasonPreview(): Date | null {
  try {
    const value = localStorage.getItem(SEASON_PREVIEW_KEY);
    const match = value && /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
    return match ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : null;
  } catch {
    return null;
  }
}

function readPreview(): boolean {
  try {
    return localStorage.getItem(PREVIEW_KEY) !== null;
  } catch {
    return false;
  }
}

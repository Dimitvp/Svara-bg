import { DestroyRef, Injectable, inject, signal } from '@angular/core';

/**
 * How much the animated квартал backgrounds move:
 * - `auto` — the scene follows the browser's reduced-motion setting (it then keeps only the calm
 *   motion: clouds, windows, people, cats),
 * - `on`   — everything moves, whatever that setting says,
 * - `off`  — the scene stands still.
 */
export type SceneMotion = 'auto' | 'on' | 'off';

const STORAGE_KEY = 'scene-motion';
const MODES: readonly SceneMotion[] = ['auto', 'on', 'off'];

/** The player's choice of background motion (kept on this device), and whether the tab is hidden. */
@Injectable({ providedIn: 'root' })
export class SceneMotionService {
  private readonly _mode = signal<SceneMotion>(readMode());
  private readonly _hidden = signal(document.hidden);

  readonly mode = this._mode.asReadonly();
  /** True while the tab is in the background; the scenes pause so they cost nothing. */
  readonly hidden = this._hidden.asReadonly();

  constructor() {
    const onVisibility = () => this._hidden.set(document.hidden);
    document.addEventListener('visibilitychange', onVisibility);
    inject(DestroyRef).onDestroy(() => document.removeEventListener('visibilitychange', onVisibility));
  }

  setMode(mode: SceneMotion): void {
    this._mode.set(mode);
    try { localStorage.setItem(STORAGE_KEY, mode); } catch { /* storage blocked: kept for this visit only */ }
  }
}

function readMode(): SceneMotion {
  try {
    const stored = localStorage.getItem(STORAGE_KEY) as SceneMotion | null;
    return stored && MODES.includes(stored) ? stored : 'auto';
  } catch {
    return 'auto';
  }
}

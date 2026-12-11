import { DestroyRef, Injectable } from '@angular/core';

/**
 * Keeps the screen on while a page needs it (a phone dimming mid-hand makes the player miss
 * their turn). The browser drops the lock whenever the page is hidden, so it is taken again
 * when the page comes back. Browsers without the Screen Wake Lock API just sleep as usual.
 */
@Injectable({ providedIn: 'root' })
export class ScreenWakeLockService {
  private sentinel: WakeLockSentinel | null = null;
  private holders = 0;

  private readonly onVisibilityChange = () => {
    if (document.visibilityState === 'visible' && this.holders > 0) void this.acquire();
  };

  /** Keeps the screen on until the given owner is destroyed. */
  holdUntilDestroyed(owner: DestroyRef): void {
    if (!('wakeLock' in navigator)) return;
    if (this.holders++ === 0) {
      document.addEventListener('visibilitychange', this.onVisibilityChange);
      void this.acquire();
    }
    owner.onDestroy(() => this.releaseOne());
  }

  private async acquire(): Promise<void> {
    if (this.sentinel && !this.sentinel.released) return;
    try {
      this.sentinel = await navigator.wakeLock.request('screen');
    } catch {
      // Refused (battery saver, page not visible yet): the screen simply may sleep.
      this.sentinel = null;
    }
  }

  private releaseOne(): void {
    if (--this.holders > 0) return;
    document.removeEventListener('visibilitychange', this.onVisibilityChange);
    void this.sentinel?.release().catch(() => {});
    this.sentinel = null;
  }
}

import { DestroyRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ScreenWakeLockService } from './screen-wake-lock.service';

/** A DestroyRef the test destroys by hand. */
function owner() {
  const callbacks: (() => void)[] = [];
  const ref = { onDestroy: (cb: () => void) => { callbacks.push(cb); return () => {}; } } as unknown as DestroyRef;
  return { ref, destroy: () => callbacks.forEach(cb => cb()) };
}

describe('ScreenWakeLockService', () => {
  let requests: number;
  let releases: number;

  beforeEach(() => {
    requests = 0;
    releases = 0;
    Object.defineProperty(navigator, 'wakeLock', {
      configurable: true,
      value: {
        request: async () => {
          requests++;
          return { released: false, release: async () => { releases++; } };
        },
      },
    });
    TestBed.resetTestingModule();
  });

  afterEach(() => { delete (navigator as unknown as Record<string, unknown>)['wakeLock']; });

  const settle = () => new Promise(resolve => setTimeout(resolve));

  it('takes the lock once for any number of holders and releases it after the last one', async () => {
    const service = TestBed.inject(ScreenWakeLockService);
    const first = owner(), second = owner();

    service.holdUntilDestroyed(first.ref);
    service.holdUntilDestroyed(second.ref);
    await settle();
    expect(requests).toBe(1);

    first.destroy();
    await settle();
    expect(releases).toBe(0);

    second.destroy();
    await settle();
    expect(releases).toBe(1);
  });

  it('does nothing where the browser has no wake lock', async () => {
    delete (navigator as unknown as Record<string, unknown>)['wakeLock'];
    const service = TestBed.inject(ScreenWakeLockService);
    const table = owner();

    expect(() => { service.holdUntilDestroyed(table.ref); table.destroy(); }).not.toThrow();
  });
});

import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { Subject } from 'rxjs';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { GameHubService, gameHubReconnectPolicy } from './game-hub.service';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';

/**
 * F2: restoring table membership after a SignalR automatic reconnect.
 * These tests exercise the private rejoinAfterReconnect() handler directly against a fake
 * HubConnection (invoke() spy) — connect() itself is never invoked, so no real WebSocket/JWT
 * plumbing is needed. Accessing the private method/field via `as any` is a deliberate, narrow
 * pragmatic choice: the reconnect sequencing is the behavior under test, not the public API shape.
 */
describe('GameHubService reconnect handling', () => {
  let service: GameHubService;
  let invoke: ReturnType<typeof vi.fn>;
  let toastSuccess: ReturnType<typeof vi.fn>;
  let toastError: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    invoke = vi.fn().mockResolvedValue(undefined);
    toastSuccess = vi.fn();
    toastError = vi.fn();
    navigate = vi.fn();

    TestBed.configureTestingModule({
      providers: [
        GameHubService,
        {
          provide: AuthService,
          useValue: {
            getToken: () => 'fake-token',
            avatarUrl: () => null,
            avatarOffsetX: () => null,
            avatarOffsetY: () => null,
            avatarZoom: () => null,
            profileRefreshed$: new Subject<void>(),
            refreshProfile: vi.fn().mockResolvedValue(undefined),
          },
        },
        { provide: ToastService, useValue: { success: toastSuccess, error: toastError, info: vi.fn() } },
        { provide: Router, useValue: { navigate } },
      ],
    });

    service = TestBed.inject(GameHubService);
    // Bypass connect() entirely — inject a fake HubConnection with just the surface
    // rejoinAfterReconnect (and ngOnDestroy, on TestBed teardown) actually touches.
    (service as unknown as { connection: { invoke: typeof invoke; stop: () => Promise<void> } }).connection =
      { invoke, stop: vi.fn().mockResolvedValue(undefined) };
  });

  const rejoinAfterReconnect = () =>
    (service as unknown as { rejoinAfterReconnect(): Promise<void> }).rejoinAfterReconnect();

  it('seated at a table: invokes RejoinTable then RequestTableState, and toasts success', async () => {
    service.seatedTableId.set('table-1');

    await rejoinAfterReconnect();

    expect(invoke.mock.calls).toEqual([
      ['RejoinTable', 'table-1'],
      ['RequestTableState', 'table-1'],
    ]);
    expect(toastSuccess).toHaveBeenCalledWith('Връзката е възстановена.');
    expect(toastError).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
    expect(service.seatedTableId()).toBe('table-1');
  });

  it('observing two tables: invokes WatchTable for each, and toasts success', async () => {
    service.watchedTableIds.set(new Set(['t1', 't2']));

    await rejoinAfterReconnect();

    const watchCalls = invoke.mock.calls.filter(c => c[0] === 'WatchTable');
    expect(watchCalls).toEqual(expect.arrayContaining([['WatchTable', 't1'], ['WatchTable', 't2']]));
    expect(watchCalls).toHaveLength(2);
    expect(toastSuccess).toHaveBeenCalledWith('Връзката е възстановена.');
  });

  it('one watched table rejects (e.g. password-protected): skipped silently, the other still watched', async () => {
    service.watchedTableIds.set(new Set(['locked', 'open']));
    invoke.mockImplementation((method: string, tableId: string) =>
      method === 'WatchTable' && tableId === 'locked'
        ? Promise.reject(new Error('Грешна парола за маса.'))
        : Promise.resolve(undefined));

    await expect(rejoinAfterReconnect()).resolves.toBeUndefined();

    const watchCalls = invoke.mock.calls.filter(c => c[0] === 'WatchTable');
    expect(watchCalls).toEqual(expect.arrayContaining([['WatchTable', 'locked'], ['WatchTable', 'open']]));
    expect(toastSuccess).toHaveBeenCalledWith('Връзката е възстановена.');
  });

  it('rejoin failure: clears seatedTableId, toasts the timeout message, and navigates to lobby', async () => {
    service.seatedTableId.set('table-1');
    invoke.mockImplementation((method: string) =>
      method === 'RejoinTable'
        ? Promise.reject(new Error('Не си на тази маса.'))
        : Promise.resolve(undefined));

    await rejoinAfterReconnect();

    expect(service.seatedTableId()).toBeNull();
    expect(service.currentTableState()).toBeNull();
    expect(toastError).toHaveBeenCalledWith('Връзката беше прекъсната твърде дълго. Върнат си в лобито.');
    expect(navigate).toHaveBeenCalledWith(['/lobby']);
    expect(toastSuccess).not.toHaveBeenCalled();
    // RequestTableState must never be attempted once RejoinTable itself failed.
    expect(invoke.mock.calls.some(c => c[0] === 'RequestTableState')).toBe(false);
  });
});

describe('GameHubService on ServerRestarting', () => {
  it('forgets the seat, tells the player their chips are back and returns them to the lobby', () => {
    const toastInfo = vi.fn();
    const navigate  = vi.fn();
    const refreshProfile = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [
        GameHubService,
        { provide: AuthService, useValue: { getToken: () => 'fake-token', profileRefreshed$: new Subject<void>(), refreshProfile } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn(), info: toastInfo } },
        { provide: Router, useValue: { navigate } },
      ],
    });
    const service = TestBed.inject(GameHubService);
    service.seatedTableId.set('table-1');

    vi.useFakeTimers();
    try {
      (service as unknown as { onServerRestarting(): void }).onServerRestarting();

      expect(service.seatedTableId()).toBeNull();
      expect(service.currentTableState()).toBeNull();
      expect(toastInfo).toHaveBeenCalledWith('Сървърът се рестартира. Стотинките ти са върнати.');
      expect(navigate).toHaveBeenCalledWith(['/lobby']);
      // The credit lands just after the message: the balance is re-read a little later.
      expect(refreshProfile).not.toHaveBeenCalled();
      vi.advanceTimersByTime(3_000);
      expect(refreshProfile).toHaveBeenCalled();
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('gameHubReconnectPolicy', () => {
  // Cumulative retry times while the server still holds the seat (30 s): the whole point is that
  // an outage of a few seconds is recovered well before the seat is released.
  const delays = (elapsedAtEachRetry: number[]) =>
    elapsedAtEachRetry.map((elapsedMilliseconds, previousRetryCount) =>
      gameHubReconnectPolicy.nextRetryDelayInMilliseconds({ previousRetryCount, elapsedMilliseconds, retryReason: new Error() }));

  afterEach(() => vi.restoreAllMocks());

  it('retries immediately, then every 2 s while the seat can still be saved', () => {
    vi.spyOn(Math, 'random').mockReturnValue(0.5); // no jitter
    expect(delays([0, 100, 2_100, 12_100, 29_900])).toEqual([0, 2_000, 2_000, 2_000, 2_000]);
  });

  it('jitters the 2 s retry by up to ±500 ms', () => {
    vi.spyOn(Math, 'random').mockReturnValueOnce(0).mockReturnValueOnce(0.999999);
    expect(delays([0, 100, 2_100]).slice(1)).toEqual([1_500, 2_500]);
  });

  it('backs off to 10 s once the seat is gone, and gives up after a minute', () => {
    expect(delays([0, 100, 31_000, 45_000, 59_000, 61_000]).slice(2)).toEqual([10_000, 10_000, 10_000, null]);
  });
});

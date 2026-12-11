import { TestBed } from '@angular/core/testing';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { ChatHubService } from './chat-hub.service';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';

/**
 * F2b: restoring chat group membership after a SignalR automatic reconnect. Same approach as
 * game-hub.service.spec.ts: the private rejoinAfterReconnect() handler runs against a fake
 * HubConnection (invoke() spy), so no real WebSocket is needed.
 */
describe('ChatHubService reconnect handling', () => {
  let service: ChatHubService;
  let invoke: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    invoke = vi.fn().mockResolvedValue(undefined);

    TestBed.configureTestingModule({
      providers: [
        ChatHubService,
        { provide: AuthService, useValue: { getToken: () => 'fake-token', playerId: () => 'me' } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });

    service = TestBed.inject(ChatHubService);
    // A connected fake: joinGlobal()/joinTable() go straight to invoke(), as on a live connection.
    (service as unknown as { connection: object }).connection =
      { invoke, stop: vi.fn().mockResolvedValue(undefined), state: 'Connected' };
  });

  afterEach(() => vi.restoreAllMocks());

  const rejoinAfterReconnect = () =>
    (service as unknown as { rejoinAfterReconnect(): Promise<void> }).rejoinAfterReconnect();

  it('in the global chat only: rejoins the global group, nothing else', async () => {
    await service.joinGlobal();
    invoke.mockClear();

    await rejoinAfterReconnect();

    expect(invoke.mock.calls).toEqual([['JoinGlobal']]);
  });

  it('in the global chat and a table chat: rejoins both', async () => {
    await service.joinGlobal();
    await service.joinTable('table-1');
    invoke.mockClear();

    await rejoinAfterReconnect();

    expect(invoke.mock.calls).toEqual([['JoinGlobal'], ['JoinTable', 'table-1']]);
  });

  it('a failed rejoin is logged and swallowed, and the other group is still rejoined', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    await service.joinGlobal();
    await service.joinTable('table-1');
    invoke.mockReset();
    invoke.mockImplementation((method: string) =>
      method === 'JoinGlobal' ? Promise.reject(new Error('boom')) : Promise.resolve(undefined));

    await expect(rejoinAfterReconnect()).resolves.toBeUndefined();

    expect(invoke.mock.calls).toEqual([['JoinGlobal'], ['JoinTable', 'table-1']]);
    expect(warn).toHaveBeenCalledOnce();
  });

  it('a table chat that now refuses the rejoin is dropped quietly, with no toast', async () => {
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    const toast = TestBed.inject(ToastService);
    await service.joinTable('table-1');
    invoke.mockImplementation((method: string) =>
      method === 'JoinTable' ? Promise.reject(new Error('Чатът на тази маса е само за играчите')) : Promise.resolve(undefined));

    await expect(rejoinAfterReconnect()).resolves.toBeUndefined();

    expect(service.tableChatId()).toBeNull();
    expect(toast.error).not.toHaveBeenCalled();
    expect(toast.info).not.toHaveBeenCalled();
  });

  it('a refused joinTable rejects and leaves no table chat membership behind', async () => {
    invoke.mockRejectedValue(new Error('Чатът на тази маса е само за играчите'));

    await expect(service.joinTable('table-1')).rejects.toThrow();

    expect(service.tableChatId()).toBeNull();
  });

  it('left groups are not rejoined', async () => {
    await service.joinGlobal();
    await service.joinTable('table-1');
    await service.leaveGlobal();
    await service.leaveTable('table-1');
    invoke.mockClear();

    await rejoinAfterReconnect();

    expect(invoke).not.toHaveBeenCalled();
    expect(service.inGlobal()).toBe(false);
    expect(service.tableChatId()).toBeNull();
  });

  it('leaving a table chat that is no longer the current one keeps the current one', async () => {
    await service.joinTable('table-1');
    await service.joinTable('table-2');

    await service.leaveTable('table-1');

    expect(service.tableChatId()).toBe('table-2');
  });
});

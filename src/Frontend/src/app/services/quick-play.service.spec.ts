import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { environment } from '../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { GameHubService } from './game-hub.service';
import { QuickPlayService } from './quick-play.service';

const LIVE_TABLE = {
  tableId: 'live', isHouseTable: true, hasPassword: false, seatsOccupied: 3, seatsTotal: 9,
  botsSeated: 3, anteAmount: 10, maxBuyIn: null, phase: 'NormalBet',
};

describe('QuickPlayService', () => {
  const startGuestSession = vi.fn();
  const joinTable         = vi.fn();
  const navigate          = vi.fn();
  let signedIn: boolean;

  beforeEach(() => {
    signedIn = false;
    startGuestSession.mockReset().mockResolvedValue(undefined);
    joinTable.mockReset().mockResolvedValue(undefined);
    navigate.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(),
        { provide: AuthService, useValue: { ready: Promise.resolve(), isAuthenticated: () => signedIn, chips: () => 1000, startGuestSession } },
        { provide: GameHubService, useValue: { joinTable } },
        { provide: Router, useValue: { navigate } },
      ],
    });
  });

  async function startWith(tables: object[]): Promise<void> {
    const started = TestBed.inject(QuickPlayService).start();
    const http    = TestBed.inject(HttpTestingController);
    await vi.waitFor(() => http.expectOne(`${environment.gameApiUrl}/tables`).flush(tables));
    await started;
  }

  it('seats a new guest at a live table', async () => {
    await startWith([LIVE_TABLE]);

    expect(startGuestSession).toHaveBeenCalledOnce();
    expect(joinTable).toHaveBeenCalledWith('live', 100);
    expect(navigate).toHaveBeenCalledWith(['/table', 'live']);
  });

  it('keeps the account of a player who is already signed in', async () => {
    signedIn = true;

    await startWith([LIVE_TABLE]);

    expect(startGuestSession).not.toHaveBeenCalled();
  });

  it('opens the lobby when no table is live', async () => {
    await startWith([]);

    expect(joinTable).not.toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/lobby']);
  });

  it('opens the lobby when the seat is refused', async () => {
    joinTable.mockRejectedValue(new Error('full'));

    await startWith([LIVE_TABLE]);

    expect(navigate).toHaveBeenCalledWith(['/lobby']);
  });

  it('fails without a session', async () => {
    startGuestSession.mockRejectedValue(new Error('offline'));

    await expect(TestBed.inject(QuickPlayService).start()).rejects.toThrow('offline');
    expect(navigate).not.toHaveBeenCalled();
  });
});

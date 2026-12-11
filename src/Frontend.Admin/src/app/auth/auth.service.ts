import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  BeginEnrollmentResponse,
  ConfirmEnrollmentResponse,
  LoginResponse,
  PendingTotpResetResponse,
  SessionResponse,
  StepUpResponse,
} from '../shared/models/auth.models';

/**
 * Session and step-up tokens live only in memory (never localStorage/sessionStorage) — the same
 * choice the player-facing app makes for its access token, to keep tokens out of reach of any XSS.
 * The tradeoff: a page reload logs the operator out. For a 30-minute admin session with no refresh
 * endpoint, that's an acceptable default, not an oversight — re-entering a TOTP code is quick.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly baseUrl = environment.adminApiUrl;

  private readonly _sessionToken = signal<string | null>(null);
  private readonly _displayName = signal<string | null>(null);
  private readonly _stepUpToken = signal<string | null>(null);

  /** Holds the short-lived pending token between /auth/login and enroll/verify — cleared on use. */
  private pendingToken: string | null = null;

  readonly isAuthenticated = computed(() => this._sessionToken() !== null);
  readonly displayName = computed(() => this._displayName());

  /** This admin's own id, read from the session JWT's `sub` claim — nothing to fetch, the token
   *  already carries it. Used to tell "my own request" apart in the dual-control list UI. */
  readonly adminId = computed(() => {
    const token = this._sessionToken();
    return token ? decodeJwtSubject(token) : null;
  });

  getSessionToken(): string | null {
    return this._sessionToken();
  }

  getStepUpToken(): string | null {
    return this._stepUpToken();
  }

  async login(email: string, password: string): Promise<LoginResponse> {
    const response = await firstValueFrom(
      this.http.post<LoginResponse>(`${this.baseUrl}/auth/login`, { email, password }),
    );
    this.pendingToken = response.pendingToken;
    return response;
  }

  async beginEnrollment(): Promise<BeginEnrollmentResponse> {
    return firstValueFrom(
      this.http.post<BeginEnrollmentResponse>(`${this.baseUrl}/auth/enroll/begin`, {
        pendingToken: this.pendingToken,
      }),
    );
  }

  async confirmEnrollment(code: string): Promise<ConfirmEnrollmentResponse> {
    const response = await firstValueFrom(
      this.http.post<ConfirmEnrollmentResponse>(`${this.baseUrl}/auth/enroll/confirm`, {
        pendingToken: this.pendingToken,
        code,
      }),
    );
    this.applySession(response.sessionToken);
    this.pendingToken = null;
    return response;
  }

  async verifyTotp(code: string): Promise<SessionResponse> {
    const response = await firstValueFrom(
      this.http.post<SessionResponse>(`${this.baseUrl}/auth/login/verify-totp`, {
        pendingToken: this.pendingToken,
        code,
      }),
    );
    this.applySession(response.sessionToken);
    this._displayName.set(response.displayName);
    this.pendingToken = null;
    return response;
  }

  /** Alternate second factor for when the authenticator device itself is lost. */
  async verifyBackupCode(code: string): Promise<SessionResponse> {
    const response = await firstValueFrom(
      this.http.post<SessionResponse>(`${this.baseUrl}/auth/login/verify-backup-code`, {
        pendingToken: this.pendingToken,
        code,
      }),
    );
    this.applySession(response.sessionToken);
    this._displayName.set(response.displayName);
    this.pendingToken = null;
    return response;
  }

  /** Checks whether a teammate has requested a 2FA reset for whoever holds this pending login. */
  async getPendingTotpReset(): Promise<PendingTotpResetResponse> {
    return firstValueFrom(
      this.http.post<PendingTotpResetResponse>(`${this.baseUrl}/auth/login/pending-totp-reset`, {
        pendingToken: this.pendingToken,
      }),
    );
  }

  /**
   * Self-approves a teammate's reset request via the still-valid pending token (proof of password),
   * clearing 2FA server-side. Deliberately does NOT clear `pendingToken` — the same token continues
   * straight into a fresh `beginEnrollment()`/`confirmEnrollment()` for the new QR code.
   */
  async approveTotpReset(requestId: string): Promise<void> {
    await firstValueFrom(
      this.http.post<void>(`${this.baseUrl}/auth/login/approve-totp-reset`, {
        pendingToken: this.pendingToken,
        requestId,
      }),
    );
  }

  /** Step-up re-auth for a sensitive action — see CLAUDE.md dual-control policy. */
  async reauth(password: string): Promise<StepUpResponse> {
    const response = await firstValueFrom(
      this.http.post<StepUpResponse>(`${this.baseUrl}/auth/reauth`, { password }),
    );
    this._stepUpToken.set(response.stepUpToken);
    return response;
  }

  logout(): void {
    this._sessionToken.set(null);
    this._displayName.set(null);
    this._stepUpToken.set(null);
    this.pendingToken = null;
    this.router.navigateByUrl('/login');
  }

  private applySession(sessionToken: string): void {
    this._sessionToken.set(sessionToken);
    this._stepUpToken.set(null);
  }
}

/** Reads the `sub` claim out of a JWT without verifying it — safe here only because this is our own
 *  session token, already trusted (the backend verifies every request); never use this to trust a
 *  token from anywhere else. */
function decodeJwtSubject(token: string): string | null {
  try {
    const payload = token.split('.')[1];
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
    const json = decodeURIComponent(
      atob(base64)
        .split('')
        .map((c) => '%' + c.charCodeAt(0).toString(16).padStart(2, '0'))
        .join(''),
    );
    return JSON.parse(json).sub ?? null;
  } catch {
    return null;
  }
}

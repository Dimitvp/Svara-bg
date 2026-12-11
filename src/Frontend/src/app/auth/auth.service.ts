import { Injectable, computed, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom, Subject } from 'rxjs';
import { environment } from '../../environments/environment';
import { TokenResponse, UserInfo } from '../shared/models/auth.model';
import { ToastService } from '../shared/services/toast.service';

const PKCE_VERIFIER_KEY = 'pkce_verifier';
const PKCE_STATE_KEY    = 'pkce_state';
const REFRESH_TOKEN_KEY = 'refresh_token';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly _token         = signal<string | null>(null);
  private readonly _playerId      = signal<string | null>(null);
  private readonly _displayName   = signal<string | null>(null);
  private readonly _chips         = signal<number>(0);
  private readonly _avatarUrl     = signal<string | null>(null);
  private readonly _avatarOffsetX = signal<number | null>(null);
  private readonly _avatarOffsetY = signal<number | null>(null);
  private readonly _avatarZoom    = signal<number | null>(null);
  private readonly _isGuest       = signal<boolean>(false);

  readonly profileRefreshed$ = new Subject<void>();

  readonly isAuthenticated = computed(() => this._token() !== null);
  readonly playerId        = computed(() => this._playerId());
  readonly displayName     = computed(() => this._displayName());
  readonly chips           = computed(() => this._chips());
  readonly avatarUrl       = computed(() => this._avatarUrl());
  readonly avatarOffsetX   = computed(() => this._avatarOffsetX());
  readonly avatarOffsetY   = computed(() => this._avatarOffsetY());
  readonly avatarZoom      = computed(() => this._avatarZoom());
  readonly isGuest         = computed(() => this._isGuest());

  private readonly _ready: Promise<void>;
  get ready(): Promise<void> { return this._ready; }

  private _refreshPromise: Promise<void> | null = null;

  constructor(
    private readonly http:  HttpClient,
    private readonly toast: ToastService,
  ) {
    // Defer by one microtask so the constructor returns before any HTTP request
    // fires through the authInterceptor. The interceptor calls inject(AuthService),
    // which throws NG0200 (circular dep) if AuthService is still constructing.
    this._ready = Promise.resolve().then(() => this.restoreSession());
  }

  getToken(): string | null {
    return this._token();
  }

  // Called by ProfileComponent after profile updates to keep signals fresh.
  refreshProfile(): Promise<void> {
    const token = this._token();
    if (!token) return Promise.resolve();
    return firstValueFrom(
      this.http.get<UserInfo>(`${environment.identityUrl}/connect/userinfo`, {
        headers: { Authorization: `Bearer ${token}` },
      }),
    ).then(info => {
      this._displayName.set(info.name);
      if (info.chips   !== undefined) this._chips.set(info.chips);
      if (info.picture !== undefined) this._avatarUrl.set(info.picture ?? null);
      this._avatarOffsetX.set(info.avatarOffsetX ?? null);
      this._avatarOffsetY.set(info.avatarOffsetY ?? null);
      this._avatarZoom.set(info.avatarZoom ?? null);
      this._isGuest.set(info.isGuest ?? false);
      this.profileRefreshed$.next();
    }).catch(() => {});
  }

  startLogin(): void {
    const verifier   = this.generateVerifier();
    const state      = this.generateVerifier();
    sessionStorage.setItem(PKCE_VERIFIER_KEY, verifier);
    sessionStorage.setItem(PKCE_STATE_KEY, state);

    this.computeChallenge(verifier).then(challenge => {
      const params = new URLSearchParams({
        client_id:             environment.oauthClientId,
        redirect_uri:          environment.oauthRedirectUri,
        response_type:         'code',
        scope:                 environment.oauthScopes,
        code_challenge:        challenge,
        code_challenge_method: 'S256',
        state,
      });
      window.location.href = `${environment.identityUrl}/connect/authorize?${params}`;
    }).catch(() => {
      this.toast.error('Грешка при стартиране на влизането. Опитай отново.');
    });
  }

  async exchangeCode(code: string, returnedState: string): Promise<void> {
    const verifier = sessionStorage.getItem(PKCE_VERIFIER_KEY);
    const state    = sessionStorage.getItem(PKCE_STATE_KEY);

    sessionStorage.removeItem(PKCE_VERIFIER_KEY);
    sessionStorage.removeItem(PKCE_STATE_KEY);

    if (!verifier || !state || state !== returnedState) {
      throw new Error('Invalid PKCE state');
    }

    const body = new HttpParams()
      .set('grant_type',    'authorization_code')
      .set('client_id',     environment.oauthClientId)
      .set('code',          code)
      .set('redirect_uri',  environment.oauthRedirectUri)
      .set('code_verifier', verifier);

    const tokens = await firstValueFrom(
      this.http.post<TokenResponse>(`${environment.identityUrl}/connect/token`, body.toString(), {
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      }),
    );

    await this.applyTokens(tokens);
  }

  // Guest session: same /connect/token endpoint as everything else, just a
  // different grant_type — so refresh/interceptor/applyTokens all work unchanged.
  async startGuestSession(): Promise<void> {
    const body = new HttpParams()
      .set('grant_type', 'urn:svara:params:oauth:grant-type:guest')
      .set('client_id',  environment.oauthClientId)
      .set('scope',      'openid profile game stats chat offline_access');

    const tokens = await firstValueFrom(
      this.http.post<TokenResponse>(`${environment.identityUrl}/connect/token`, body.toString(), {
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      }),
    );

    await this.applyTokens(tokens);
  }

  async refresh(): Promise<void> {
    if (this._refreshPromise) return this._refreshPromise;
    this._refreshPromise = this._performRefresh().finally(() => {
      this._refreshPromise = null;
    });
    return this._refreshPromise;
  }

  private async _performRefresh(): Promise<void> {
    const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
    if (!refreshToken) throw new Error('No refresh token');

    const body = new HttpParams()
      .set('grant_type',    'refresh_token')
      .set('client_id',     environment.oauthClientId)
      .set('refresh_token', refreshToken);

    const tokens = await firstValueFrom(
      this.http.post<TokenResponse>(`${environment.identityUrl}/connect/token`, body.toString(), {
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      }),
    );

    await this.applyTokens(tokens);
  }

  logout(): void {
    this._token.set(null);
    this._playerId.set(null);
    this._displayName.set(null);
    this._chips.set(0);
    this._avatarUrl.set(null);
    this._avatarOffsetX.set(null);
    this._avatarOffsetY.set(null);
    this._avatarZoom.set(null);
    this._isGuest.set(false);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    // Redirect to the Identity server's logout endpoint to clear the server-side
    // session cookie. Without this the cookie persists and the next /connect/authorize
    // request auto-issues a new code, silently re-authenticating the user.
    const params = new URLSearchParams({
      post_logout_redirect_uri: `${window.location.origin}/`,
    });
    window.location.href = `${environment.identityUrl}/connect/logout?${params}`;
  }

  private async applyTokens(tokens: TokenResponse): Promise<void> {
    this._token.set(tokens.access_token);

    if (tokens.refresh_token) {
      localStorage.setItem(REFRESH_TOKEN_KEY, tokens.refresh_token);
    }

    const info = await firstValueFrom(
      this.http.get<UserInfo>(`${environment.identityUrl}/connect/userinfo`, {
        headers: { Authorization: `Bearer ${tokens.access_token}` },
      }),
    );

    this._playerId.set(info.sub);
    this._displayName.set(info.name);
    if (info.chips   !== undefined) this._chips.set(info.chips);
    if (info.picture !== undefined) this._avatarUrl.set(info.picture ?? null);
    this._avatarOffsetX.set(info.avatarOffsetX ?? null);
    this._avatarOffsetY.set(info.avatarOffsetY ?? null);
    this._avatarZoom.set(info.avatarZoom ?? null);
    this._isGuest.set(info.isGuest ?? false);
  }

  private async restoreSession(): Promise<void> {
    const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
    if (refreshToken) {
      try {
        await this.refresh();
      } catch {
        localStorage.removeItem(REFRESH_TOKEN_KEY);
        this.toast.info('Сесията изтече. Влез отново.');
      }
    }
  }

  private generateVerifier(): string {
    const bytes = new Uint8Array(32);
    crypto.getRandomValues(bytes);
    return this.base64UrlEncode(bytes);
  }

  private async computeChallenge(verifier: string): Promise<string> {
    const encoded = new TextEncoder().encode(verifier);
    const digest  = await crypto.subtle.digest('SHA-256', encoded);
    return this.base64UrlEncode(new Uint8Array(digest));
  }

  private base64UrlEncode(bytes: Uint8Array): string {
    return btoa(String.fromCharCode(...bytes))
      .replace(/\+/g, '-')
      .replace(/\//g, '_')
      .replace(/=/g, '');
  }
}

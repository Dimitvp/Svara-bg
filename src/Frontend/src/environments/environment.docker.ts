/**
 * Settings shared by every build served from the frontend nginx container — production and the
 * local Docker stack alike: all API/hub URLs are relative and proxied by that nginx. Kept free
 * of the analytics website id so the local build (environment.local.ts) never even contains it.
 */
export const dockerEnvironment = {
  production: true,
  identityUrl:    '',
  identityApiUrl: '',               // Uses nginx proxy at /users/
  gameApiUrl:     '/api/game',
  statsApiUrl:    '/api/stats',
  chatApiUrl:     '/api/chat',
  gameHubUrl:     '/gamehub',
  chatHubUrl:     '/chathub',
  oauthClientId:     'svara-spa',
  oauthRedirectUri:  `${window.location.origin}/auth/callback`,
  oauthScopes:       'openid profile email offline_access game stats chat',
} as const;

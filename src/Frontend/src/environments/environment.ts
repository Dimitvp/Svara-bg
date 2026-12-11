export const environment = {
  production: false,
  identityUrl:    'http://localhost:5001',
  identityApiUrl: '',               // Uses nginx proxy at /users/ in Docker
  gameApiUrl:     '/api/game',
  statsApiUrl:    '/api/stats',
  chatApiUrl:     '/api/chat',
  gameHubUrl:     '/gamehub',
  chatHubUrl:     '/chathub',
  oauthClientId:     'svara-spa',
  oauthRedirectUri:  'http://localhost:4200/auth/callback',
  oauthScopes:       'openid profile email offline_access game stats chat',
  umamiWebsiteId:    null as string | null,
} as const;

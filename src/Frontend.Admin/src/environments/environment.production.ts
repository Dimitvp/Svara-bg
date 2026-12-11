// Relative path: nginx (see nginx.conf) proxies /api/ to the admin backend container over the
// Docker network, so only the UI's own port needs an SSH tunnel in production, not a second one
// for the API, and there's no cross-origin request at all (no CORS involved in production).
export const environment = {
  production: true,
  adminApiUrl: '/api',
};

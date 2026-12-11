import { inject } from '@angular/core';
import { HttpInterceptorFn, HttpRequest, HttpHandlerFn } from '@angular/common/http';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth      = inject(AuthService);
  const sentToken = auth.getToken();
  return next(attachToken(req, sentToken)).pipe(
    catchError(err => {
      if (err.status !== 401) return throwError(() => err);
      // Never retry identity service endpoints to avoid infinite loops.
      if (req.url.includes('/connect/')) return throwError(() => err);
      return from(
        // Wait for session restore, then refresh only if the token hasn't already changed.
        // During startup: ready resolves with a new token — retry directly without a second refresh.
        // Mid-session expiry: ready resolves immediately with the same stale token — refresh needed.
        auth.ready.then(() => {
          const currentToken = auth.getToken();
          if (currentToken && currentToken !== sentToken) return;
          return auth.refresh();
        }),
      ).pipe(
        switchMap(() => next(attachToken(req, auth.getToken()))),
        catchError(refreshErr => {
          auth.logout();
          return throwError(() => refreshErr);
        }),
      );
    }),
  );
};

function attachToken(req: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  if (!token) return req;
  return req.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

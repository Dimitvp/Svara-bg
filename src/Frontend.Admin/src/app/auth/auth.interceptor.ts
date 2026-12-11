import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { WITH_STEP_UP } from './step-up.context';

const STEP_UP_HEADER = 'X-Step-Up-Token';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);

  let authedReq = req;
  const sessionToken = auth.getSessionToken();
  if (sessionToken) {
    authedReq = authedReq.clone({
      setHeaders: { Authorization: `Bearer ${sessionToken}` },
    });
  }

  if (req.context.get(WITH_STEP_UP)) {
    const stepUpToken = auth.getStepUpToken();
    if (stepUpToken) {
      authedReq = authedReq.clone({ setHeaders: { [STEP_UP_HEADER]: stepUpToken } });
    }
  }

  return next(authedReq).pipe(
    catchError((err) => {
      // A session token rejected outright (not a login/enroll attempt itself) means the 30-minute
      // session expired — send the operator back to log in rather than showing a confusing error.
      if (err.status === 401 && sessionToken && !req.url.includes('/auth/')) {
        auth.logout();
      }
      return throwError(() => err);
    }),
  );
};

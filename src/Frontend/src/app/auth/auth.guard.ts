import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

// A guest session is a real access token too (isAuthenticated() is true for
// guests), so this guard alone already lets guests into lobby/table — that is
// intentional, they're allowed to play. Routes guests must NOT reach use
// fullAccountGuard below instead.
export const authGuard: CanActivateFn = async () => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  await auth.ready;

  if (auth.isAuthenticated()) return true;

  return router.createUrlTree(['/login']);
};

// Like authGuard, but excludes guest sessions — for routes guests must not
// reach (friends, stats, profile, chat history, messages, kibik).
export const fullAccountGuard: CanActivateFn = async () => {
  const auth   = inject(AuthService);
  const router = inject(Router);

  await auth.ready;

  if (auth.isAuthenticated() && !auth.isGuest()) return true;

  return router.createUrlTree(auth.isGuest() ? ['/lobby'] : ['/login']);
};

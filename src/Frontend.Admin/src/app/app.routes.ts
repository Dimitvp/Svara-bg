import { Routes } from '@angular/router';
import { authGuard } from './auth/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./auth/login/login').then((m) => m.Login),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./shared/components/shell/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'players' },
      {
        path: 'players',
        loadComponent: () => import('./players/player-list/player-list').then((m) => m.PlayerList),
      },
      {
        path: 'players/:id',
        loadComponent: () => import('./players/player-detail/player-detail').then((m) => m.PlayerDetail),
      },
      {
        path: 'dual-control',
        loadComponent: () =>
          import('./dual-control/dual-control-list/dual-control-list').then((m) => m.DualControlList),
      },
      {
        path: 'bots',
        loadComponent: () => import('./bots/bots').then((m) => m.Bots),
      },
      {
        path: 'audit-log',
        loadComponent: () => import('./audit-log/audit-log').then((m) => m.AuditLog),
      },
    ],
  },
  { path: '**', redirectTo: 'players' },
];

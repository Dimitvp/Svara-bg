import { Routes } from '@angular/router';
import { authGuard, fullAccountGuard } from './auth/auth.guard';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./landing/landing').then(m => m.LandingComponent),
  },
  {
    path: 'login',
    loadComponent: () => import('./auth/login/login').then(m => m.LoginComponent),
  },
  {
    path: 'register',
    loadComponent: () => import('./auth/register/register').then(m => m.RegisterComponent),
  },
  {
    path: 'auth/callback',
    loadComponent: () => import('./auth/callback/callback').then(m => m.CallbackComponent),
  },
  {
    path: 'lobby',
    loadComponent: () => import('./lobby/lobby').then(m => m.LobbyComponent),
    canActivate: [authGuard],
  },
  {
    path: 'table/:id',
    loadComponent: () => import('./game/game-table').then(m => m.GameTableComponent),
    canActivate: [authGuard],
  },
  {
    path: 'profile',
    loadComponent: () => import('./profile/profile').then(m => m.ProfileComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'stats',
    loadComponent: () => import('./stats/leaderboard').then(m => m.LeaderboardComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'players/:id',
    loadComponent: () => import('./stats/player-stats').then(m => m.PlayerStatsComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'chip-history',
    loadComponent: () => import('./chip-history/chip-history').then(m => m.ChipHistoryComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'rules',
    loadComponent: () => import('./rules/rules').then(m => m.RulesComponent),
  },
  {
    path: 'platform-rules',
    loadComponent: () => import('./platform-rules/platform-rules').then(m => m.PlatformRulesComponent),
  },
  {
    path: 'bots',
    loadComponent: () => import('./bots-info/bots-info').then(m => m.BotsInfoComponent),
  },
  {
    path: 'privacy',
    loadComponent: () => import('./privacy/privacy').then(m => m.PrivacyComponent),
  },
  {
    path: 'terms',
    loadComponent: () => import('./terms/terms').then(m => m.TermsComponent),
  },
  {
    path: 'contact',
    loadComponent: () => import('./contact/contact').then(m => m.ContactComponent),
  },
  {
    path: 'messages',
    loadComponent: () => import('./messages/messages').then(m => m.MessagesComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'friends',
    loadComponent: () => import('./friends/friends').then(m => m.FriendsComponent),
    canActivate: [fullAccountGuard],
  },
  {
    path: 'kibik',
    loadComponent: () => import('./kibik/kibik-view.component').then(m => m.KibikViewComponent),
    canActivate: [fullAccountGuard],
  },
  { path: '**', redirectTo: '' },
];

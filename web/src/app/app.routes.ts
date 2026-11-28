import { Routes } from '@angular/router';
import { goscGuard, zalogowanyGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'logowanie',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/login/login').then((m) => m.Login),
  },
  {
    path: 'rejestracja',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/auth/rejestracja').then((m) => m.Rejestracja),
  },
  {
    path: 'potwierdz-email',
    loadComponent: () => import('./features/auth/potwierdz-email').then((m) => m.PotwierdzEmail),
  },
  {
    path: 'nie-pamietam-hasla',
    canActivate: [goscGuard],
    loadComponent: () =>
      import('./features/auth/zapomnialem-hasla').then((m) => m.ZapomnialemHasla),
  },
  {
    path: 'reset-hasla',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/auth/reset-hasla').then((m) => m.ResetHasla),
  },
  {
    path: 'konto',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/konto/konto').then((m) => m.Konto),
  },
  {
    path: 'konto/potwierdz-email',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/konto/potwierdz-zmiane-email').then((m) => m.PotwierdzZmianeEmail),
  },
  {
    path: 'konto/mfa',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/konto/mfa').then((m) => m.Mfa),
  },
  {
    path: 'firma/nowa',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/firma/nowa-firma').then((m) => m.NowaFirma),
  },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/start/start').then((m) => m.Start),
  },
  { path: '**', redirectTo: '' },
];

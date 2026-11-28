import { Routes } from '@angular/router';
import { goscGuard, zalogowanyGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'logowanie',
    canActivate: [goscGuard],
    loadComponent: () => import('./features/login/login').then((m) => m.Login),
  },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/start/start').then((m) => m.Start),
  },
  { path: '**', redirectTo: '' },
];

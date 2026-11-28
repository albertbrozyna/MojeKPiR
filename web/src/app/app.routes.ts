import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/start/start').then((m) => m.Start),
  },
  { path: '**', redirectTo: '' },
];

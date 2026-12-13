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
    path: 'ustawienia/czlonkowie',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/czlonkowie').then((m) => m.Czlonkowie),
  },
  {
    path: 'ustawienia/role',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/role').then((m) => m.RoleStrona),
  },
  {
    path: 'ustawienia/klucze-api',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/klucze-api').then((m) => m.KluczeApi),
  },
  {
    path: 'ustawienia/audyt',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/audyt').then((m) => m.Audyt),
  },
  {
    path: 'ustawienia/akcje',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/akcje-strona').then((m) => m.AkcjeStrona),
  },
  {
    path: 'wymiana',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wymiana/wymiana').then((m) => m.Wymiana),
  },
  {
    path: 'wyciagi',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/wyciagi/wyciagi').then((m) => m.Wyciagi),
  },
  {
    path: 'ustawienia/webhooki',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/webhooki/webhooki').then((m) => m.Webhooki),
  },
  {
    path: 'ustawienia/pola-wlasne',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/ustawienia/pola-wlasne/pola-wlasne').then((m) => m.PolaWlasne),
  },
  {
    path: 'zaproszenie',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/zaproszenie').then((m) => m.Zaproszenie),
  },
  {
    path: 'kontrahenci',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahenci-lista').then((m) => m.KontrahenciLista),
  },
  {
    path: 'kontrahenci/nowy',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahent-formularz').then((m) => m.KontrahentFormularz),
  },
  {
    path: 'kontrahenci/:id',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/kontrahenci/kontrahent-formularz').then((m) => m.KontrahentFormularz),
  },
  {
    path: 'katalog',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/katalog/katalog-lista').then((m) => m.KatalogLista),
  },
  {
    path: 'katalog/nowy',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/katalog/katalog-formularz').then((m) => m.KatalogFormularz),
  },
  {
    path: 'katalog/:id',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/katalog/katalog-formularz').then((m) => m.KatalogFormularz),
  },
  {
    path: 'firma',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/firma/firma-strona').then((m) => m.FirmaStrona),
  },
  {
    path: 'raporty',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/raporty/raporty').then((m) => m.Raporty),
  },
  {
    path: 'agent',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/agent/agent').then((m) => m.AgentStrona),
  },
  {
    path: 'kalendarz',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kalendarz/kalendarz').then((m) => m.Kalendarz),
  },
  {
    path: 'kalendarz/terminy',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/kalendarz/terminy-wlasne').then((m) => m.TerminyWlasne),
  },
  {
    path: 'powiadomienia',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/powiadomienia/powiadomienia').then((m) => m.PowiadomieniaStrona),
  },
  {
    path: 'powiadomienia/preferencje',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/powiadomienia/preferencje').then((m) => m.PreferencjePowiadomienStrona),
  },
  {
    path: 'ustawienia/numeracja',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/numeracja').then((m) => m.Numeracja),
  },
  {
    path: 'biuro',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-start').then((m) => m.BiuroStart),
  },
  {
    path: 'biuro/accept-invitation',
    canActivate: [zalogowanyGuard],
    loadComponent: () =>
      import('./features/biuro/biuro-zaproszenie').then((m) => m.BiuroZaproszenie),
  },
  {
    path: 'biuro/:id',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-klienci').then((m) => m.BiuroKlienci),
  },
  {
    path: 'biuro/:id/zespol',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-zespol').then((m) => m.BiuroZespol),
  },
  {
    path: 'biuro/:id/powiazania',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/biuro/biuro-powiazania').then((m) => m.BiuroPowiazania),
  },
  {
    path: 'ustawienia/dostep-biura',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/ustawienia/dostep-biura').then((m) => m.DostepBiura),
  },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [zalogowanyGuard],
    loadComponent: () => import('./features/start/start').then((m) => m.Start),
  },
  { path: '**', redirectTo: '' },
];

import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionService } from './session.service';

/** Wpuszcza tylko z aktywną sesją; decyzje o uprawnieniach należą do serwera (menu/`_actions`), nie do guardów. */
export const zalogowanyGuard: CanActivateFn = (_route, state) => {
  const sesja = inject(SessionService);
  const router = inject(Router);
  return sesja.zalogowany()
    ? true
    : router.createUrlTree(['/logowanie'], { queryParams: { powrot: state.url } });
};

export const goscGuard: CanActivateFn = () => {
  const sesja = inject(SessionService);
  return sesja.zalogowany() ? inject(Router).createUrlTree(['/']) : true;
};

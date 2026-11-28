import { HttpInterceptorFn } from '@angular/common/http';

const METODY_ZMIENIAJACE = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

/**
 * Dla żądań zmieniających stan dołącza token CSRF (ADR-042). Token pochodzi z `GET /bff/csrf`
 * i jest trzymany wyłącznie w pamięci (nigdy w storage); odświeżany po logowaniu/MFA/zmianie firmy.
 */
let tokenCsrf: { header: string; token: string } | null = null;

export function ustawTokenCsrf(token: { header: string; token: string } | null): void {
  tokenCsrf = token;
}

export const csrfInterceptor: HttpInterceptorFn = (req, next) => {
  if (tokenCsrf && METODY_ZMIENIAJACE.has(req.method)) {
    return next(req.clone({ setHeaders: { [tokenCsrf.header]: tokenCsrf.token } }));
  }
  return next(req);
};

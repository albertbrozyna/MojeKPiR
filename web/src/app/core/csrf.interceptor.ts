import { HttpInterceptorFn } from '@angular/common/http';

const METODY_ZMIENIAJACE = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

/**
 * Dla żądań zmieniających stan dołącza token CSRF (nagłówek `X-CSRF`, ADR-042).
 * Token pochodzi z `GET /bff/csrf` i jest trzymany wyłącznie w pamięci (nigdy w storage).
 * Pobieranie tokenu i jego odświeżanie po logowaniu dojdzie w F1a.
 */
let tokenCsrf: string | null = null;

export function ustawTokenCsrf(token: string | null): void {
  tokenCsrf = token;
}

export const csrfInterceptor: HttpInterceptorFn = (req, next) => {
  if (tokenCsrf && METODY_ZMIENIAJACE.has(req.method)) {
    return next(req.clone({ setHeaders: { 'X-CSRF': tokenCsrf } }));
  }
  return next(req);
};

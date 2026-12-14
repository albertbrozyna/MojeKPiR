import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { JezykService } from './jezyk.service';

/** Dokłada `Accept-Language` z bieżącego języka interfejsu do żądań API (błędy walidacji po stronie serwera). */
export const jezykInterceptor: HttpInterceptorFn = (req, next) => {
  const kod = inject(JezykService).biezacy();
  return kod && req.url.startsWith('/api/') && !req.headers.has('Accept-Language')
    ? next(req.clone({ setHeaders: { 'Accept-Language': kod } }))
    : next(req);
};

import { registerLocaleData } from '@angular/common';
import localePl from '@angular/common/locales/pl';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  LOCALE_ID,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { TitleStrategy, provideRouter } from '@angular/router';
import { routes } from './app.routes';
import { SessionService } from './core/auth/session.service';
import { stepUpInterceptor } from './core/auth/step-up.interceptor';
import { jezykInterceptor } from './core/jezyk/jezyk.interceptor';
import { JezykService } from './core/jezyk/jezyk.service';
import { csrfInterceptor } from './core/csrf.interceptor';
import { TytulStrategia } from './core/tytul-strategia';

registerLocaleData(localePl);

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    { provide: TitleStrategy, useClass: TytulStrategia },
    provideHttpClient(
      withFetch(),
      withInterceptors([stepUpInterceptor, csrfInterceptor, jezykInterceptor]),
    ),
    provideAppInitializer(async () => {
      const sesja = inject(SessionService);
      await sesja.start().catch(() => undefined);
      await inject(JezykService)
        .start(sesja.zalogowany())
        .catch(() => undefined);
    }),
    { provide: LOCALE_ID, useValue: 'pl' },
  ],
};

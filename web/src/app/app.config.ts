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
import { TitleStrategy, provideRouter, withViewTransitions } from '@angular/router';
import { routes } from './app.routes';
import { SessionService } from './core/auth/session.service';
import { stepUpInterceptor } from './core/auth/step-up.interceptor';
import { jezykInterceptor } from './core/jezyk/jezyk.interceptor';
import { JezykService } from './core/jezyk/jezyk.service';
import { csrfInterceptor } from './core/csrf.interceptor';
import { WygladService } from './core/wyglad/wyglad.service';
import { TytulStrategia } from './core/tytul-strategia';

registerLocaleData(localePl);

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withViewTransitions({ skipInitialTransition: true })),
    { provide: TitleStrategy, useClass: TytulStrategia },
    provideHttpClient(
      withFetch(),
      withInterceptors([stepUpInterceptor, csrfInterceptor, jezykInterceptor]),
    ),
    provideAppInitializer(async () => {
      // Wszystkie `inject()` przed pierwszym `await` — później nie ma już kontekstu wstrzykiwania.
      const sesja = inject(SessionService);
      const jezyk = inject(JezykService);
      inject(WygladService); // ustawia kolory, zanim cokolwiek się narysuje
      await sesja.start().catch(() => undefined);
      await jezyk.start(sesja.zalogowany()).catch(() => undefined);
    }),
    { provide: LOCALE_ID, useValue: 'pl' },
  ],
};

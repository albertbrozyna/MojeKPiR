import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ustawTokenCsrf } from '../csrf.interceptor';
import { zapomnijFiltryKarty } from '../storage/filtry-list';
import { CsrfOdpowiedz, Kontekst, WynikLogowania } from './models';

/**
 * Stan sesji w pamięci (signals). Uwierzytelnienie = ciasteczko HttpOnly ustawiane przez BFF (ADR-042);
 * SPA nie widzi ani nie przechowuje tokenów. Uprawnienia pochodzą z serwera (`/me/kontekst`), nie z kodu.
 */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly _kontekst = signal<Kontekst | null>(null);
  private readonly _gotowy = signal(false);

  readonly kontekst = this._kontekst.asReadonly();
  readonly gotowy = this._gotowy.asReadonly();
  readonly zalogowany = computed(() => this._kontekst() !== null);
  readonly menu = computed(() =>
    [...(this._kontekst()?.navigation ?? [])].sort((a, b) => a.kolejnosc - b.kolejnosc),
  );

  /** Pobiera token CSRF; wołać na starcie i po każdej zmianie tożsamości (token jest z nią związany). */
  async odswiezCsrf(): Promise<void> {
    const odp = await firstValueFrom(this.http.get<CsrfOdpowiedz>('/bff/csrf'));
    ustawTokenCsrf({ header: odp.headerName, token: odp.token });
  }

  /** Ładuje kontekst; 401 oznacza brak sesji (nie błąd). */
  async zaladuj(): Promise<void> {
    try {
      this._kontekst.set(await firstValueFrom(this.http.get<Kontekst>('/api/v1/me/kontekst')));
    } catch {
      this._kontekst.set(null);
    } finally {
      this._gotowy.set(true);
    }
  }

  async start(): Promise<void> {
    await this.odswiezCsrf().catch(() => undefined);
    await this.zaladuj();
    await this.wybierzJedynaFirme().catch(() => undefined);
  }

  async zaloguj(email: string, haslo: string): Promise<WynikLogowania> {
    const wynik = await firstValueFrom(
      this.http.post<WynikLogowania>('/bff/login', { email, password: haslo }),
    );
    zapomnijFiltryKarty();
    if (wynik.authenticated) {
      await this.poZmianieTozsamosci();
    }
    return wynik;
  }

  async zalogujMfa(mfaToken: string, kod: string): Promise<void> {
    await firstValueFrom(this.http.post('/bff/login/mfa', { mfaToken, code: kod }));
    await this.poZmianieTozsamosci();
  }

  async stepUp(kod: string | null, haslo: string | null): Promise<void> {
    await firstValueFrom(this.http.post('/bff/step-up', { code: kod, password: haslo }));
    await this.poZmianieTozsamosci();
  }

  async przelaczFirme(tenantId: string): Promise<void> {
    await firstValueFrom(this.http.post('/bff/switch-tenant', { tenantId }));
    await this.poZmianieTozsamosci();
  }

  async wyloguj(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/bff/logout', {}));
    } finally {
      zapomnijFiltryKarty();
      this._kontekst.set(null);
      await this.odswiezCsrf().catch(() => undefined);
    }
  }

  private async poZmianieTozsamosci(): Promise<void> {
    await this.odswiezCsrf();
    await this.zaladuj();
    await this.wybierzJedynaFirme();
  }

  /** Użytkownik z jedną firmą nie ma nic do wyboru: bez aktywnej firmy menu byłoby puste (błąd znaleziony w e2e). */
  private async wybierzJedynaFirme(): Promise<void> {
    const ctx = this._kontekst();
    const jedyna = ctx?.firms.length === 1 ? ctx.firms[0] : undefined;
    if (ctx && !ctx.activeFirm && jedyna) {
      await firstValueFrom(this.http.post('/bff/switch-tenant', { tenantId: jedyna.id }));
      await this.odswiezCsrf();
      await this.zaladuj();
    }
  }
}

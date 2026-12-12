import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SessionService } from '../auth/session.service';

export type RolaBiura = 'Wlasciciel' | 'Operator' | 'Asystent';

export interface Biuro {
  id: string;
  nazwa: string;
  rola: RolaBiura;
  utworzonoO: string;
}

export interface CzlonekBiura {
  userId: string;
  email: string | null;
  rola: RolaBiura;
  status: string;
  grupy: string[];
  dolaczonoO: string;
}

export interface ZaproszenieBiura {
  id: string;
  email: string;
  rola: RolaBiura;
  grupy: string[];
  status: string;
  wygasaO: string;
}

export interface GrupaBiura {
  id: string;
  nazwa: string;
  opis: string | null;
  czlonkowie: string[];
}

export interface DozwolonaRola {
  rolaId: string;
  nazwa: string;
}

export interface Powiazanie {
  id: string;
  biuroId: string;
  tenantId: string;
  biuroNazwa: string | null;
  klientNazwa: string | null;
  status: 'Zadane' | 'ZaproszoneBiuro' | 'Aktywne' | 'Odwolane';
  zgodaKlientaO: string | null;
  zgodaBiuraO: string | null;
  odwolanoO: string | null;
  odwolalStrona: string | null;
  dozwoloneRole: DozwolonaRola[];
  utworzonoO: string;
}

export interface WpisDostepu {
  podmiotTyp: 'Grupa' | 'Osoba';
  podmiotId: string;
  rolaId: string;
}

export interface MacierzKlienta {
  powiazanie: Powiazanie;
  wpisy: WpisDostepu[];
}

export interface MetrykiKlienta {
  terminyWKrotce: number | null;
  najblizszyTermin: string | null;
  najblizszyTerminTytul: string | null;
  ostatniImportO: string | null;
  nieprzeczytanePowiadomienia: number | null;
}

export interface KlientBiura {
  powiazanieId: string;
  tenantId: string;
  nazwa: string | null;
  maDostep: boolean;
  role: string[];
  metryki: MetrykiKlienta | null;
}

export interface WpisDziennika {
  id: string;
  seq: number;
  occurredAt: string;
  actorType: string;
  actorId: string | null;
  action: string;
  resourceType: string | null;
  outcome: string;
  biuroId: string | null;
}

const BIURO = '/api/v1/biuro';
const DOSTEP = '/api/v1/dostep-biura';

/** Klient API biura rachunkowego (ADR-063). Zakres biura jest rozstrzygany przez serwer z członkostwa — SPA niczego nie „wybiera” sama. */
@Injectable({ providedIn: 'root' })
export class BiuroService {
  private readonly http = inject(HttpClient);
  private readonly sesja = inject(SessionService);

  biura = () => firstValueFrom(this.http.get<Biuro[]>(BIURO));
  utworz = (nazwa: string) => firstValueFrom(this.http.post<Biuro>(BIURO, { nazwa }));

  czlonkowie = (biuroId: string) =>
    firstValueFrom(this.http.get<CzlonekBiura[]>(`${BIURO}/${biuroId}/czlonkowie`));
  zmienCzlonka = (
    biuroId: string,
    userId: string,
    rola: RolaBiura,
    grupy: string[],
    aktywny: boolean,
  ) =>
    firstValueFrom(
      this.http.put<CzlonekBiura>(`${BIURO}/${biuroId}/czlonkowie/${userId}`, {
        rola,
        grupy,
        aktywny,
      }),
    );
  usunCzlonka = (biuroId: string, userId: string) =>
    firstValueFrom(this.http.delete(`${BIURO}/${biuroId}/czlonkowie/${userId}`));

  zaproszenia = (biuroId: string) =>
    firstValueFrom(this.http.get<ZaproszenieBiura[]>(`${BIURO}/${biuroId}/zaproszenia`));
  zaprosCzlonka = (biuroId: string, email: string, rola: RolaBiura, grupy: string[]) =>
    firstValueFrom(
      this.http.post<ZaproszenieBiura>(`${BIURO}/${biuroId}/zaproszenia`, { email, rola, grupy }),
    );
  anulujZaproszenie = (biuroId: string, id: string) =>
    firstValueFrom(this.http.delete(`${BIURO}/${biuroId}/zaproszenia/${id}`));
  akceptujZaproszenie = (token: string) =>
    firstValueFrom(
      this.http.post<Biuro>(
        `/api/v1/me/zaproszenia-biura/${encodeURIComponent(token)}/akceptuj`,
        {},
      ),
    );

  grupy = (biuroId: string) =>
    firstValueFrom(this.http.get<GrupaBiura[]>(`${BIURO}/${biuroId}/grupy`));
  utworzGrupe = (biuroId: string, nazwa: string, opis: string | null) =>
    firstValueFrom(this.http.post<GrupaBiura>(`${BIURO}/${biuroId}/grupy`, { nazwa, opis }));
  usunGrupe = (biuroId: string, grupaId: string) =>
    firstValueFrom(this.http.delete(`${BIURO}/${biuroId}/grupy/${grupaId}`));
  ustawCzlonkowGrupy = (biuroId: string, grupaId: string, userIds: string[]) =>
    firstValueFrom(
      this.http.put<GrupaBiura>(`${BIURO}/${biuroId}/grupy/${grupaId}/czlonkowie`, { userIds }),
    );

  powiazania = (biuroId: string) =>
    firstValueFrom(this.http.get<Powiazanie[]>(`${BIURO}/${biuroId}/powiazania`));
  popros = (biuroId: string, tenantId: string) =>
    firstValueFrom(this.http.post<Powiazanie>(`${BIURO}/${biuroId}/powiazania`, { tenantId }));
  akceptujPowiazanie = (biuroId: string, id: string) =>
    firstValueFrom(this.http.post<Powiazanie>(`${BIURO}/${biuroId}/powiazania/${id}/akceptuj`, {}));
  odwolajPowiazanie = (biuroId: string, id: string) =>
    firstValueFrom(this.http.post<Powiazanie>(`${BIURO}/${biuroId}/powiazania/${id}/odwolaj`, {}));

  macierz = (biuroId: string) =>
    firstValueFrom(this.http.get<MacierzKlienta[]>(`${BIURO}/${biuroId}/macierz`));
  ustawDostep = (biuroId: string, tenantId: string, wpisy: WpisDostepu[]) =>
    firstValueFrom(
      this.http.put<MacierzKlienta>(`${BIURO}/${biuroId}/klienci/${tenantId}/dostep`, { wpisy }),
    );

  klienci = (biuroId: string) =>
    firstValueFrom(this.http.get<KlientBiura[]>(`${BIURO}/${biuroId}/klienci`));

  /** Przełączenie na firmę klienta przez kanał cookie (BFF); po zmianie tożsamości odświeża CSRF i kontekst SPA. */
  async przelaczNaKlienta(biuroId: string, tenantId: string): Promise<void> {
    await firstValueFrom(this.http.post(`/bff/biuro/${biuroId}/klienci/${tenantId}/przelacz`, {}));
    await this.sesja.odswiezCsrf();
    await this.sesja.zaladuj();
  }

  // Strona firmy klienta (właściciel firmy).
  powiazaniaFirmy = () => firstValueFrom(this.http.get<Powiazanie[]>(`${DOSTEP}/powiazania`));
  zaprosBiuro = (biuroId: string, rolaIds: string[]) =>
    firstValueFrom(this.http.post<Powiazanie>(`${DOSTEP}/powiazania`, { biuroId, rolaIds }));
  zatwierdz = (id: string, rolaIds: string[]) =>
    firstValueFrom(this.http.post<Powiazanie>(`${DOSTEP}/powiazania/${id}/zatwierdz`, { rolaIds }));
  ustawSufit = (id: string, rolaIds: string[]) =>
    firstValueFrom(this.http.put<Powiazanie>(`${DOSTEP}/powiazania/${id}/role`, { rolaIds }));
  odwolajFirmy = (id: string) =>
    firstValueFrom(this.http.post<Powiazanie>(`${DOSTEP}/powiazania/${id}/odwolaj`, {}));
  dziennik = () => firstValueFrom(this.http.get<WpisDziennika[]>(`${DOSTEP}/dziennik`));
  zaprosKlienta = (email: string) =>
    firstValueFrom(this.http.post('/api/v1/klienci-firmy/zaproszenia', { email }));
}

import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Czlonek {
  userId: string;
  email: string | null;
  status: string;
  roleIds: string[];
  dolaczonoO: string;
}
export interface Zaproszenie {
  id: string;
  email: string;
  rolaId: string;
  status: string;
  wygasaO: string;
}
export interface Rola {
  id: string;
  nazwa: string;
  opis: string | null;
  systemowa: boolean;
  uprawnienia: string[];
  liczbaCzlonkow: number;
}
export interface Uprawnienie {
  kod: string;
  akcja: string;
  opis: string;
  tylkoWlasciciel: boolean;
}
export interface GrupaUprawnien {
  modul: string;
  zasob: string;
  uprawnienia: Uprawnienie[];
}
export interface KluczApi {
  id: string;
  nazwa: string;
  prefiks: string;
  uprawnienia: string[];
  wygasaO: string;
  ostatnioUzyto: string | null;
  odwolany: boolean;
}
export interface UtworzonyKlucz {
  klucz: KluczApi;
  sekret: string;
}
export interface WpisAudytu {
  id: string;
  seq: number;
  occurredAt: string;
  actorType: string;
  actorId: string | null;
  action: string;
  resourceType: string | null;
  resourceId: string | null;
  outcome: string;
  before: string | null;
  after: string | null;
}
export interface StronaAudytu {
  items: WpisAudytu[];
  nextCursor: number | null;
}
export interface FiltrAudytu {
  akcja?: string;
  typZasobu?: string;
  kursor?: number;
}
export interface WeryfikacjaAudytu {
  ok: boolean;
  checkedEntries: number;
  brokenSeq: number | null;
  reason: string | null;
}

const API = '/api/v1';

/** Administracja firmy: członkowie, zaproszenia, role, klucze API, audyt. Autoryzację egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);

  czlonkowie = () => firstValueFrom(this.http.get<Czlonek[]>(`${API}/czlonkowie`));
  zawies = (id: string) => firstValueFrom(this.http.post(`${API}/czlonkowie/${id}/zawies`, {}));
  przywroc = (id: string) => firstValueFrom(this.http.post(`${API}/czlonkowie/${id}/przywroc`, {}));
  usunCzlonka = (id: string) => firstValueFrom(this.http.delete(`${API}/czlonkowie/${id}`));
  zmienRoleCzlonka = (id: string, roleIds: string[]) =>
    firstValueFrom(this.http.patch(`${API}/czlonkowie/${id}/role`, { roleIds }));

  zaproszenia = () => firstValueFrom(this.http.get<Zaproszenie[]>(`${API}/zaproszenia`));
  zapros = (email: string, rolaId: string) =>
    firstValueFrom(
      this.http.post<Zaproszenie>(
        `${API}/zaproszenia`,
        { email, rolaId },
        {
          headers: { 'Idempotency-Key': crypto.randomUUID() },
        },
      ),
    );
  cofnijZaproszenie = (id: string) => firstValueFrom(this.http.delete(`${API}/zaproszenia/${id}`));
  akceptujZaproszenie = (token: string) =>
    firstValueFrom(
      this.http.post(`${API}/me/zaproszenia/${encodeURIComponent(token)}/akceptuj`, {}),
    );
  odrzucZaproszenie = (token: string) =>
    firstValueFrom(this.http.post(`${API}/me/zaproszenia/${encodeURIComponent(token)}/odrzuc`, {}));

  role = () => firstValueFrom(this.http.get<Rola[]>(`${API}/role`));
  /** API zwraca katalog pogrupowany (moduł/zasób); UI potrzebuje płaskiej listy (błąd z e2e: puste etykiety checkboxów). */
  katalogUprawnien = async (): Promise<Uprawnienie[]> => {
    const odp = await firstValueFrom(
      this.http.get<(Uprawnienie | GrupaUprawnien)[]>(`${API}/uprawnienia`),
    );
    return odp.flatMap((p) => ('uprawnienia' in p ? p.uprawnienia : [p]));
  };
  utworzRole = (nazwa: string, opis: string | null, uprawnienia: string[]) =>
    firstValueFrom(
      this.http.post<Rola>(
        `${API}/role`,
        { nazwa, opis, uprawnienia, kopiaZ: null },
        {
          headers: { 'Idempotency-Key': crypto.randomUUID() },
        },
      ),
    );
  ustawUprawnieniaRoli = (id: string, uprawnienia: string[]) =>
    firstValueFrom(this.http.put(`${API}/role/${id}/uprawnienia`, { uprawnienia }));
  usunRole = (id: string) => firstValueFrom(this.http.delete(`${API}/role/${id}`));

  klucze = () => firstValueFrom(this.http.get<KluczApi[]>(`${API}/klucze-api`));
  utworzKlucz = (nazwa: string, uprawnienia: string[], dniWaznosci: number) =>
    firstValueFrom(
      this.http.post<UtworzonyKlucz>(`${API}/klucze-api`, { nazwa, uprawnienia, dniWaznosci }),
    );
  odwolajKlucz = (id: string) => firstValueFrom(this.http.delete(`${API}/klucze-api/${id}`));

  audyt = (f: FiltrAudytu) => {
    let p = new HttpParams().set('limit', 50);
    if (f.akcja) p = p.set('akcja', f.akcja);
    if (f.typZasobu) p = p.set('typZasobu', f.typZasobu);
    if (f.kursor !== undefined) p = p.set('kursor', f.kursor);
    return firstValueFrom(this.http.get<StronaAudytu>(`${API}/audyt`, { params: p }));
  };
  weryfikujAudyt = () =>
    firstValueFrom(this.http.post<WeryfikacjaAudytu>(`${API}/audyt/weryfikacja`, {}));
}

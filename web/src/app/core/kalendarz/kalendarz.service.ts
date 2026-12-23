import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type StatusWpisu = 'Wlasny' | 'Zweryfikowane' | 'Niezweryfikowane';
export type Czestotliwosc = 'Brak' | 'Dziennie' | 'Tygodniowo' | 'Miesiecznie' | 'Rocznie';
export type Przesuniecie = 'Brak' | 'Nastepny' | 'Poprzedni';

export interface WpisKalendarza {
  id: string;
  data: string;
  tytul: string;
  opis: string | null;
  zrodlo: string;
  zrodloNazwa: string;
  status: StatusWpisu;
  terminId: string | null;
  klucz: string | null;
  podstawa: string | null;
  wykonany: boolean;
  /** Ile zostało do zapłaty (prognoza); `null`, gdy nieznane albo brak uprawnienia. */
  kwota: string | null;
  link: string | null;
}

export interface ZrodloTerminow {
  kod: string;
  nazwa: string;
  status: 'Zweryfikowane' | 'Niezweryfikowane';
  wlaczone: boolean;
  wlaczoneDomyslnie: boolean;
  uwagi: string | null;
}

export interface TerminWlasny {
  id: string;
  tytul: string;
  opis: string | null;
  data: string;
  czestotliwosc: Czestotliwosc;
  interwal: number;
  powtarzajDo: string | null;
  liczbaWystapien: number | null;
  przesuniecie: Przesuniecie;
  przypomnijDniWczesniej: number[];
  adresatUserId: string | null;
  aktywny: boolean;
  ukonczony: boolean;
  utworzonoO: string;
}

export interface DaneTerminu {
  tytul: string;
  data: string;
  opis?: string | null;
  czestotliwosc: Czestotliwosc;
  interwal: number;
  powtarzajDo?: string | null;
  liczbaWystapien?: number | null;
  przesuniecie: Przesuniecie;
  przypomnijDniWczesniej: number[];
  adresatUserId?: string | null;
  aktywny: boolean;
}

const API = '/api/v1/kalendarz';

/** Kalendarz terminów (ADR-057): widok łączony, terminy własne i źródła terminów. Autoryzację i walidację egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class KalendarzService {
  private readonly http = inject(HttpClient);

  widok = (od: string, doDaty: string) =>
    firstValueFrom(
      this.http.get<WpisKalendarza[]>(API, {
        params: new HttpParams().set('dataOd', od).set('dataDo', doDaty),
      }),
    );

  oznacz = (id: string, wykonany: boolean) =>
    firstValueFrom(this.http.put(`${API}/wykonane`, { id, wykonany }));

  eksport = (od: string, doDaty: string) =>
    firstValueFrom(
      this.http.get(`${API}/eksport.ics`, {
        params: new HttpParams().set('dataOd', od).set('dataDo', doDaty),
        responseType: 'blob',
      }),
    );

  zrodla = () => firstValueFrom(this.http.get<ZrodloTerminow[]>(`${API}/zrodla`));

  ustawZrodlo = (kod: string, wlaczone: boolean) =>
    firstValueFrom(this.http.put<ZrodloTerminow>(`${API}/zrodla`, { kod, wlaczone }));

  terminy = () => firstValueFrom(this.http.get<TerminWlasny[]>(`${API}/terminy`));

  utworz = (dane: DaneTerminu) =>
    firstValueFrom(this.http.post<TerminWlasny>(`${API}/terminy`, dane));

  zmien = (id: string, dane: DaneTerminu) =>
    firstValueFrom(this.http.put<TerminWlasny>(`${API}/terminy/${id}`, dane));

  usun = (id: string) => firstValueFrom(this.http.delete(`${API}/terminy/${id}`));

  ukoncz = (id: string) =>
    firstValueFrom(this.http.post<TerminWlasny>(`${API}/terminy/${id}/ukoncz`, {}));
}

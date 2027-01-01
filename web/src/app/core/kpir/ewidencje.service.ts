import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MetadanePola, OdpowiedzZAkcjami } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/kpir';

export type RodzajEwidencji = 'ZestawienieSprzedazy' | 'KasaRejestrujaca';

export interface PozycjaEwidencji {
  lp: number;
  rodzaj: string;
  rodzajEtykieta: string;
  data: string;
  kwota: string;
  kwotaWKsiedze: string;
  numer: string | null;
  oznaczenieRaportu: string | null;
  przyczyna: string | null;
}

/** Ewidencja sprzedaży miesiąca (zestawienie § 17 albo raporty fiskalne § 12, ADR-070); kwoty jako decimal string. */
export interface Ewidencja {
  id: string;
  rodzaj: RodzajEwidencji;
  rok: number;
  miesiac: number;
  status: 'Otwarta' | 'Wpisana';
  pozycje: PozycjaEwidencji[];
  suma: string;
  uwagi: string | null;
  wpisyKpir: string[];
}

export interface MetadaneFormularzaEwidencji {
  naDzien: string;
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
  polaPozycji: MetadanePola[];
  ukladPozycji: UkladZastosowany | null;
}

export interface UregulowanieWidok {
  data: string;
  kwota: string;
  dataPrzychodu: string | null;
}

/** Pozycja ewidencji faktur kasowych (art. 24a ust. 1da ustawy o PIT). */
export interface FakturaKasowa {
  id: string;
  dataWystawienia: string;
  rok: number;
  numer: string;
  kontrahent: string | null;
  kwotaNaleznosci: string;
  uregulowania: UregulowanieWidok[];
  uregulowano: string;
  pozostalo: string;
  dataUregulowania: string | null;
  terminPrzychodu: string | null;
  status: string;
  uwagi: string | null;
}

export interface MetadaneFakturKasowych {
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
  polaUregulowania: MetadanePola[];
  ukladUregulowania: UkladZastosowany | null;
  polaMetodyKasowej: MetadanePola[];
  ukladMetodyKasowej: UkladZastosowany | null;
}

export interface PrzeliczenieMetodyKasowej {
  dokumentow: number;
  /** Numery dokumentów, których zapis jest już w księdze. */
  doWystornowania: string[];
}

/** Znacznik metody kasowej PIT roku (art. 14c) z warunkami z reguły (limit, termin oświadczenia). */
export interface MetodaKasowa {
  rok: number;
  stosowana: boolean;
  przychodPoprzedniegoRoku: string | null;
  dataOswiadczenia: string | null;
  kontynuacja: boolean;
  rozpoczecieDzialalnosci: string | null;
  uwagi: string | null;
  limitPrzychodow: string | null;
  terminOswiadczenia: string | null;
  lataDoPowstaniaPrzychodu: number | null;
}

/** Klient API ewidencji towarzyszących księdze: ewidencje sprzedaży, faktury kasowe i metoda kasowa. */
@Injectable({ providedIn: 'root' })
export class EwidencjeService {
  private readonly http = inject(HttpClient);

  ewidencjaZAkcjami(id: string): Promise<OdpowiedzZAkcjami<Ewidencja>> {
    return firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<Ewidencja>>(`${API}/ewidencje/${id}/akcje`),
    );
  }

  metadaneEwidencji(naDzien?: string | null): Promise<MetadaneFormularzaEwidencji> {
    const params = naDzien ? new HttpParams().set('naDzien', naDzien) : undefined;
    return firstValueFrom(
      this.http.get<MetadaneFormularzaEwidencji>(`${API}/ewidencje/metadane-formularza`, {
        params,
      }),
    );
  }

  utworzEwidencje(dane: Record<string, unknown>): Promise<Ewidencja> {
    return firstValueFrom(this.http.post<Ewidencja>(`${API}/ewidencje`, dane));
  }

  zmienEwidencje(id: string, dane: Record<string, unknown>): Promise<Ewidencja> {
    return firstValueFrom(this.http.put<Ewidencja>(`${API}/ewidencje/${id}`, dane));
  }

  usunEwidencje(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/ewidencje/${id}`));
  }

  wpiszDoKsiegi(id: string): Promise<Ewidencja> {
    return firstValueFrom(
      this.http.post<Ewidencja>(`${API}/ewidencje/${id}/wpisz-do-ksiegi`, null),
    );
  }

  fakturaZAkcjami(id: string): Promise<OdpowiedzZAkcjami<FakturaKasowa>> {
    return firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<FakturaKasowa>>(`${API}/faktury-kasowe/${id}/akcje`),
    );
  }

  metadaneFaktur(): Promise<MetadaneFakturKasowych> {
    return firstValueFrom(
      this.http.get<MetadaneFakturKasowych>(`${API}/faktury-kasowe/metadane-formularza`),
    );
  }

  utworzFakture(dane: Record<string, unknown>): Promise<FakturaKasowa> {
    return firstValueFrom(this.http.post<FakturaKasowa>(`${API}/faktury-kasowe`, dane));
  }

  zmienFakture(id: string, dane: Record<string, unknown>): Promise<FakturaKasowa> {
    return firstValueFrom(this.http.put<FakturaKasowa>(`${API}/faktury-kasowe/${id}`, dane));
  }

  usunFakture(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/faktury-kasowe/${id}`));
  }

  metodaKasowa(rok: number): Promise<MetodaKasowa> {
    return firstValueFrom(this.http.get<MetodaKasowa>(`${API}/metoda-kasowa/${rok}`));
  }

  ustawMetodeKasowa(rok: number, dane: Record<string, unknown>): Promise<MetodaKasowa> {
    return firstValueFrom(this.http.put<MetodaKasowa>(`${API}/metoda-kasowa/${rok}`, dane));
  }

  /** Dopasowuje księgowanie dokumentów roku do zapisanego wyboru metody kasowej. */
  przeliczMetodeKasowa(rok: number): Promise<PrzeliczenieMetodyKasowej> {
    return firstValueFrom(
      this.http.post<PrzeliczenieMetodyKasowej>(`${API}/metoda-kasowa/${rok}/przelicz`, null),
    );
  }

  usunMetodeKasowa(rok: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/metoda-kasowa/${rok}`));
  }
}

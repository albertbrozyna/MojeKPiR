import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type TypParametru = 'text' | 'number' | 'bool' | 'date' | 'choice';
export type TypKolumny = 'text' | 'whole' | 'number' | 'money' | 'date' | 'bool';
export type Komorka = string | number | boolean | null;

export interface OpcjaParametru {
  value: string;
  label: string;
}
export interface ParametrRaportu {
  nazwa: string;
  etykieta: string;
  typ: TypParametru;
  wymagany: boolean;
  domyslna: string | null;
  opcje: OpcjaParametru[] | null;
  maksDlugosc: number | null;
  min: number | null;
  max: number | null;
}
export interface OpisRaportu {
  kod: string;
  nazwa: string;
  opis: string;
  parametry: ParametrRaportu[];
  /** Raport ułożony przez użytkownika (ADR-102). */
  wlasny?: boolean;
}
export interface KatalogRaportow {
  raporty: OpisRaportu[];
  formatyEksportu: string[];
  moznaTworzyc?: boolean;
}
export interface KolumnaRaportu {
  klucz: string;
  etykieta: string;
  typ: TypKolumny;
}
/** Podpowiedź wykresu: klucze kolumn opisujących oś i kolumn z wartościami. */
export interface OpisWykresu {
  kategorie: string[];
  serie: string[];
}
export interface WynikRaportu {
  kod: string;
  nazwa: string;
  kolumny: KolumnaRaportu[];
  wiersze: Komorka[][];
  obcieto: boolean;
  podsumowanie: Komorka[] | null;
  wykres?: OpisWykresu | null;
}
export interface PlikRaportu {
  blob: Blob;
  nazwa: string;
}

export type WartosciParametrow = Record<string, string>;

const API = '/api/v1/raporty';

/** Katalog, uruchamianie i eksport raportów (ADR-050). Autoryzację, walidację parametrów i limity egzekwuje serwer. */
@Injectable({ providedIn: 'root' })
export class RaportyService {
  private readonly http = inject(HttpClient);

  katalog = () => firstValueFrom(this.http.get<KatalogRaportow>(API));

  wykonaj = (kod: string, parametry: WartosciParametrow) =>
    firstValueFrom(
      this.http.post<WynikRaportu>(`${API}/${encodeURIComponent(kod)}/wykonaj`, { parametry }),
    );

  async eksportuj(
    kod: string,
    format: string,
    parametry: WartosciParametrow,
  ): Promise<PlikRaportu> {
    const odpowiedz: HttpResponse<Blob> = await firstValueFrom(
      this.http.post(
        `${API}/${encodeURIComponent(kod)}/eksport`,
        { parametry },
        {
          params: new HttpParams().set('format', format),
          responseType: 'blob',
          observe: 'response',
        },
      ),
    );
    const naglowek = odpowiedz.headers.get('Content-Disposition') ?? '';
    const dopasowanie = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(naglowek);
    return {
      blob: odpowiedz.body ?? new Blob(),
      nazwa: dopasowanie?.[1] ? decodeURIComponent(dopasowanie[1]) : `${kod}.${format}`,
    };
  }
}

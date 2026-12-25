import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { OpcjaParametru, ParametrRaportu, TypKolumny, WynikRaportu } from './raporty.service';

/** Tekst wielojęzyczny: kod języka → tekst. */
export type Teksty = Record<string, string>;
export type ZakresRaportu = 'ja' | 'firma';

export interface KolumnaDefinicji {
  pole: string;
  funkcja?: string | null;
  przedzial?: string | null;
  etykieta?: Teksty | null;
}
export interface FiltrDefinicji {
  pole: string;
  operator: string;
  wartosci?: string[] | null;
  pytaj?: boolean;
  etykieta?: Teksty | null;
}
export interface SortowanieDefinicji {
  kolumna: number;
  malejaco?: boolean;
}
export interface DefinicjaRaportu {
  zrodlo: string;
  kolumny: KolumnaDefinicji[];
  filtry?: FiltrDefinicji[] | null;
  sortowanie?: SortowanieDefinicji[] | null;
  okres?: string | null;
  podsumowanie?: boolean;
  wykres?: boolean;
}
export interface DaneRaportu {
  nazwa: Teksty;
  opis: Teksty;
  definicja: DefinicjaRaportu;
}
export interface RaportWlasny extends DaneRaportu {
  id: string;
  kod: string;
  zakres: ZakresRaportu;
  wersja: number;
  moznaZmieniac: boolean;
}
export interface WersjaRaportu {
  numer: number;
  nazwa: Teksty;
  definicja: DefinicjaRaportu;
  przywroconaWersja: number | null;
  utworzonoO: string;
}
export interface Opcja {
  kod: string;
  nazwa: string;
}
export interface OperatorFiltra extends Opcja {
  minWartosci: number;
  maksWartosci: number;
  moznaPytac: boolean;
}
export interface PoleZrodla {
  klucz: string;
  etykieta: string;
  typ: TypKolumny;
  poleWaluty: string | null;
  wrazliwe: boolean;
  opcje: OpcjaParametru[] | null;
  funkcje: string[];
}
export interface ZrodloRaportu extends Opcja {
  opis: string;
  maOkres: boolean;
  pola: PoleZrodla[];
}
export interface ZrodlaRaportow {
  zrodla: ZrodloRaportu[];
  operatory: Partial<Record<TypKolumny, OperatorFiltra[]>>;
  funkcje: Opcja[];
  przedzialy: Opcja[];
  okresy: Opcja[];
  moznaFirmowe: boolean;
}
export interface PodgladRaportu {
  parametry: ParametrRaportu[];
  wynik: WynikRaportu;
}

const API = '/api/v1/raporty';

/** Raporty użytkownika (ADR-102). Dostęp do źródeł i pól sprawdza serwer przy zapisie i przy każdym uruchomieniu. */
@Injectable({ providedIn: 'root' })
export class RaportyWlasneService {
  private readonly http = inject(HttpClient);

  zrodla = () => firstValueFrom(this.http.get<ZrodlaRaportow>(`${API}/zrodla`));

  pobierz = (id: string) => firstValueFrom(this.http.get<RaportWlasny>(`${API}/definicje/${id}`));

  historia = (id: string) =>
    firstValueFrom(this.http.get<WersjaRaportu[]>(`${API}/definicje/${id}/historia`));

  podglad = (definicja: DefinicjaRaportu) =>
    firstValueFrom(this.http.post<PodgladRaportu>(`${API}/definicje/podglad`, { definicja }));

  utworz = (zakres: ZakresRaportu, dane: DaneRaportu) =>
    firstValueFrom(this.http.post<RaportWlasny>(`${API}/definicje`, { zakres, ...dane }));

  zmien = (id: string, dane: DaneRaportu, oczekiwanaWersja: number) =>
    firstValueFrom(
      this.http.put<RaportWlasny>(`${API}/definicje/${id}`, { ...dane, oczekiwanaWersja }),
    );

  przywroc = (id: string, numer: number) =>
    firstValueFrom(this.http.post<RaportWlasny>(`${API}/definicje/${id}/przywroc`, { numer }));

  udostepnij = (id: string) =>
    firstValueFrom(this.http.post<RaportWlasny>(`${API}/definicje/${id}/udostepnij`, {}));

  usun = (id: string) => firstValueFrom(this.http.delete<void>(`${API}/definicje/${id}`));
}

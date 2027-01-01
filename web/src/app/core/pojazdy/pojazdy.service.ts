import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AkcjaZasobu, MetadaneListy, MetadanePola, OdpowiedzZAkcjami } from '../ui-engine/models';
import { UkladZastosowany } from '../uklady/uklad-model';

const API = '/api/v1/pojazdy';

export interface OkresUzytkowania {
  od: string;
  sposob: string;
  sposobEtykieta: string;
  podstawaEtykieta: string | null;
  ewidencja: boolean;
  licznikOd: number | null;
  terminVat26: string | null;
  vat26: string | null;
}

export interface ZamkniecieEwidencji {
  od: string;
  do: string;
  licznikOd: number;
  licznikDo: number;
  km: number;
  liczbaWpisow: number;
}

export interface MiesiacDoZamkniecia {
  od: string;
  do: string;
  licznikOd: number;
  licznikWgWpisow: number;
}

export interface ZasadaWydatku {
  kod: string;
  etykieta: string;
  podstawa: string;
  procentVat: string | null;
  procentKup: string | null;
  limit: string | null;
  wartosc: string | null;
  uwaga: string | null;
}

export interface PojazdKartaDane {
  id: string;
  nazwa: string;
  sposobEtykieta: string;
  dataDo: string | null;
  ewidencja: boolean;
  doZamkniecia: MiesiacDoZamkniecia | null;
  okresy: OkresUzytkowania[];
  zamkniecia: ZamkniecieEwidencji[];
  wydatki: ZasadaWydatku[];
  ostrzezenia: string[];
  /** Czy na karcie jest umowa leasingu. */
  leasing?: boolean;
}

export interface Przejazd {
  id: string;
  numer: number | null;
  data: string;
  zamkniety: boolean;
}

export interface Przebieg {
  wpisy: Przejazd[];
  km: number;
}

export interface RozliczeniePojazdu {
  rok: number;
  wydatki: {
    dokumentId: string;
    numer: string;
    data: string;
    rodzaj: string;
    vatOdliczony: string;
    kwota: string;
    koszt: string;
    pozaKosztem: string;
  }[];
  odpisy: { rok: number; miesiac: number; kwota: string; koszt: string; pozaKosztem: string }[];
  vatOdliczony: string;
  kwota: string;
  koszt: string;
  pozaKosztem: string;
}

export interface KorektyVatPojazdu {
  dotyczy: boolean;
  uwagi: string[];
  pozycje: {
    miesiac: string;
    procentPrzed: string | null;
    procentPo: string | null;
    pozostaloMiesiecy: number | null;
    okresMiesiecy: number | null;
    sprzedaz: boolean;
    kwota: string;
    ujeto: string;
    doUjecia: string;
  }[];
}

/** Umowa leasingu z harmonogramem opłat; `umowa` jest pusta, gdy jej nie wpisano. */
export interface LeasingPojazdu {
  umowa: ({ numer: string; finansujacy: string } & Record<string, unknown>) | null;
  oprocentowanieProc: string | null;
  sumaOplat: string | null;
  sumaOdsetek: string | null;
  sumaKosztow: string | null;
  uwagi: string[];
  oplaty: {
    rodzaj: string;
    etykieta: string;
    termin: string;
    kapital: string;
    odsetki: string;
    netto: string;
    vatKapital: string;
    vatOdsetki: string;
    brutto: string;
    koszt: string | null;
  }[];
}

export interface FormularzPojazdu {
  pola: MetadanePola[];
  uklad: UkladZastosowany | null;
}

export type NazwaFormularza =
  'karta' | 'sposob' | 'vat26' | 'wycofanie' | 'zamkniecie' | 'otwarcie' | 'przejazd' | 'leasing';

export type MetadanePojazdow = Record<NazwaFormularza, FormularzPojazdu>;

/** Klient API pojazdów i ewidencji przebiegu (`/api/v1/pojazdy`); kwoty jako decimal string (ADR-043). */
@Injectable({ providedIn: 'root' })
export class PojazdyService {
  private readonly http = inject(HttpClient);

  metadane(): Promise<MetadanePojazdow> {
    return firstValueFrom(this.http.get<MetadanePojazdow>(`${API}/metadane`));
  }

  metadanePrzebiegu(): Promise<MetadaneListy> {
    return firstValueFrom(this.http.get<MetadaneListy>(`${API}/przebieg/metadane-listy`));
  }

  karta(id: string): Promise<OdpowiedzZAkcjami<PojazdKartaDane>> {
    return firstValueFrom(this.http.get<OdpowiedzZAkcjami<PojazdKartaDane>>(`${API}/${id}`));
  }

  dodaj(dane: Record<string, unknown>, kluczIdempotencji: string): Promise<PojazdKartaDane> {
    return firstValueFrom(
      this.http.post<PojazdKartaDane>(API, dane, {
        headers: { 'Idempotency-Key': kluczIdempotencji },
      }),
    );
  }

  /** Wykonuje akcję zasobu z `_actions` pod adresem i metodą wskazaną przez serwer. */
  wykonaj(akcja: AkcjaZasobu, dane: unknown = null): Promise<unknown> {
    return firstValueFrom(
      this.http.request(akcja.method, akcja.href, {
        body: dane,
        headers: { 'Idempotency-Key': crypto.randomUUID() },
      }),
    );
  }

  przebieg(id: string, od: string, doDnia: string): Promise<Przebieg> {
    return firstValueFrom(
      this.http.get<Przebieg>(`${API}/${id}/przebieg`, { params: { dataOd: od, dataDo: doDnia } }),
    );
  }

  zmienPrzejazd(id: string, wpisId: string, dane: Record<string, unknown>): Promise<unknown> {
    return firstValueFrom(this.http.put(`${API}/${id}/przebieg/${wpisId}`, dane));
  }

  usunPrzejazd(id: string, wpisId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${API}/${id}/przebieg/${wpisId}`));
  }

  /** Korekty VAT od zakupu po zmianie sposobu używania albo sprzedaży (art. 90b ustawy o VAT). */
  leasing(id: string): Promise<LeasingPojazdu> {
    return firstValueFrom(this.http.get<LeasingPojazdu>(`${API}/${id}/leasing`));
  }

  korektyVat(id: string): Promise<KorektyVatPojazdu> {
    return firstValueFrom(this.http.get<KorektyVatPojazdu>(`${API}/${id}/korekty-vat`));
  }

  ujmijKorekteVat(id: string, miesiac: string): Promise<KorektyVatPojazdu> {
    return firstValueFrom(
      this.http.post<KorektyVatPojazdu>(`${API}/${id}/korekty-vat`, { miesiac }),
    );
  }

  rozliczenie(id: string, rok: number): Promise<RozliczeniePojazdu> {
    return firstValueFrom(
      this.http.get<RozliczeniePojazdu>(`${API}/${id}/rozliczenie`, { params: { rok } }),
    );
  }
}

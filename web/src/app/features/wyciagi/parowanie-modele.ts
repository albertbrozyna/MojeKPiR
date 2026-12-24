import type { TransakcjaBankowa } from '../../core/wyciagi/wyciagi.service';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export const URL_TRANSAKCJE = '/api/v1/wyciagi/transakcje';
export const URL_PAROWANIE = '/api/v1/wyciagi/parowanie';

export interface MetadaneParowania {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface Uzasadnienie {
  kod: string;
  opis: string;
  waga: string | null;
  wartosc: string | null;
}

export interface Propozycja {
  klucz: string;
  cel: string;
  celNazwa: string;
  pewnosc: string;
  pewna: boolean;
  uzasadnienia: Uzasadnienie[];
  rozrachunki: {
    id: string;
    numer: string;
    kontrahentNazwa: string | null;
    termin: string | null;
    saldo: string;
    kwota: string;
  }[];
  okres: string | null;
  zapisId: string | null;
}

export interface Dopasowanie {
  id: string;
  cel: string;
  celNazwa: string;
  zapisId: string | null;
  zapisUtworzony: boolean;
  okres: string | null;
  sposob: string;
  pewnosc: string | null;
  uzasadnienia: Uzasadnienie[];
  utworzonoO: string;
}

export interface TransakcjaParowania {
  transakcja: TransakcjaBankowa;
  dopasowanie: Dopasowanie | null;
}

/** Pewność 0–1 jako pełne procenty, zaokrąglone w dół: 0,999 to nie 100%. */
export function procent(pewnosc: string | null): string {
  return pewnosc === null ? '' : `${Math.floor(Number(pewnosc) * 100 + 1e-9)}%`;
}

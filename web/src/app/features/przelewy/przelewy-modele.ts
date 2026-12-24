import { HttpErrorResponse } from '@angular/common/http';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export const URL_PACZKI = '/api/v1/paczki-przelewow';

export interface MetadanePrzelewow {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

export interface WynikPrzelewu {
  kod: string;
  poziom: string;
  komunikat: string;
  stepUp: boolean;
}

/** Dane przelewu, które da się zmienić; pominięte pola uzupełnia serwer. */
export interface DanePrzelewu {
  rodzaj: string;
  rozrachunekId?: string | null;
  rachunekKontrahentaId?: string | null;
  kwota?: string | null;
  tytul?: string | null;
  mpp?: boolean;
  kwotaVat?: string | null;
  numerDokumentu?: string | null;
  symbol?: string | null;
  okres?: string | null;
}

export interface PozycjaPaczki extends DanePrzelewu {
  id: string;
  lp: number;
  kontrahentId: string | null;
  odbiorca: string;
  rachunekMaskowany: string;
  kwota: string;
  mpp: boolean;
  wyniki: WynikPrzelewu[];
  doAkceptacji: boolean;
  zablokowana: boolean;
  akceptacja: { o: string; uzasadnienie: string; kody: string[] } | null;
  zapisId: string | null;
  zapisUtworzony: boolean;
}

export interface PaczkaPrzelewow {
  id: string;
  nazwa: string | null;
  stan: string;
  rachunekFirmyId: string;
  dataRealizacji: string;
  format: string;
  liczbaPozycji: number;
  suma: string;
  dzienWeryfikacji: string | null;
  nazwaPliku: string | null;
  skrotPliku: string | null;
  dataZaplaty: string | null;
  powodAnulowania: string | null;
  wymagaPotwierdzenia: boolean;
  pozycje: PozycjaPaczki[];
}

export function etykietaStanuPaczki(stan: string): string {
  switch (stan) {
    case 'Robocza':
      return $localize`robocza`;
    case 'Zweryfikowana':
      return $localize`sprawdzona`;
    case 'Wygenerowana':
      return $localize`plik gotowy`;
    case 'Zrealizowana':
      return $localize`zrealizowana`;
    case 'Anulowana':
      return $localize`anulowana`;
    default:
      return stan;
  }
}

export function etykietaPoziomu(poziom: string): string {
  switch (poziom) {
    case 'Ok':
      return $localize`W porządku`;
    case 'Ostrzezenie':
      return $localize`Uwaga`;
    case 'Blad':
      return $localize`Błąd`;
    case 'Blokada':
      return $localize`Blokada`;
    default:
      return poziom;
  }
}

/** Z pozycji zapisanej na serwerze zostają tylko pola, które przyjmuje zapis. */
export function danePozycji(p: PozycjaPaczki): DanePrzelewu {
  return {
    rodzaj: p.rodzaj,
    rozrachunekId: p.rozrachunekId,
    rachunekKontrahentaId: p.rachunekKontrahentaId,
    kwota: p.kwota,
    tytul: p.tytul,
    mpp: p.mpp,
    kwotaVat: p.kwotaVat,
    numerDokumentu: p.numerDokumentu,
    symbol: p.symbol,
    okres: p.okres,
  };
}

/**
 * Pola ukryte układem firmy zostają przy zapisanych wartościach; bez MPP kwota VAT i numer dokumentu nie mają sensu.
 * Nowy przelew dostaje MPP z dokumentu, więc niezaznaczone pole przed pierwszym zapisem niczego nie wyłącza.
 */
export function scalPozycje(dotad: DanePrzelewu, dane: Record<string, unknown>): DanePrzelewu {
  const wynik: DanePrzelewu = { ...dotad, ...dane };
  if (wynik.mpp !== false) {
    return wynik;
  }
  return {
    ...wynik,
    mpp: dotad.mpp === undefined ? undefined : false,
    kwotaVat: null,
    numerDokumentu: null,
  };
}

/** Błąd `pozycje[2].kwota` bez nazwy przelewu nic nie mówi, więc dostaje jego opis. */
export function bledyPozycji(err: unknown, opisy: string[]): string[] | null {
  const bledy =
    err instanceof HttpErrorResponse
      ? (err.error as { errors?: Record<string, string[]> } | null)?.errors
      : null;
  if (!bledy) {
    return null;
  }
  return Object.entries(bledy).flatMap(([klucz, komunikaty]) => {
    const nr = /^pozycje\[(\d+)\]/i.exec(klucz)?.[1];
    return nr === undefined ? [] : komunikaty.map((k) => `${opisy[Number(nr)] ?? nr}: ${k}`);
  });
}

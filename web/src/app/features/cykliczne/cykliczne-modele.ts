import { HttpErrorResponse } from '@angular/common/http';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export const URL_CYKLICZNE = '/api/v1/faktury-cykliczne';

export interface ZmianaCeny {
  od: string;
  cena: string;
}

/** Dane harmonogramu wysyłane do serwera; ekran zna tylko pola, którymi sam zarządza. */
export interface DaneHarmonogramu {
  nazwa?: string | null;
  kontrahentId?: string | null;
  jezyk?: string | null;
  podstawaZwolnieniaKod?: string | null;
  pozycje: PozycjaHarmonogramu[];
  [pole: string]: unknown;
}

export interface PozycjaHarmonogramu {
  pozycjaKataloguId?: string | null;
  zmianyCeny?: ZmianaCeny[] | null;
  [pole: string]: unknown;
}

export interface Harmonogram {
  id: string;
  nazwa: string;
  kontrahentId: string;
  kontrahentNazwa: string | null;
  status: string;
  tryb: string;
  wymagaPotwierdzenia: boolean;
  czestotliwosc: string;
  co: number;
  nastepnyTermin: string | null;
  nastepnaData: string | null;
  wystawiono: number;
  liczbaWystawien: number | null;
  dataKonca: string | null;
  waluta: string;
  powod: { kod: string; komunikat: string; o: string } | null;
  potwierdzenie: { uzytkownikId: string; o: string } | null;
  dane: DaneHarmonogramu | null;
  odcisk: string | null;
}

/** Faktura, która powstanie w danym terminie. */
export interface TerminHarmonogramu {
  termin: string;
  dataWystawienia: string;
  okresOd: string;
  okresDo: string;
  pominiety: boolean;
  zalegly: boolean;
  dataSprzedazy: string | null;
  terminPlatnosci: string | null;
  waluta: string;
  netto: string | null;
  vat: string | null;
  brutto: string | null;
  uwagi: string | null;
  pozycje: { nazwa: string; ilosc: string; jednostka: string | null; wartosc: string }[];
  ostrzezenia: string[];
  blad: string | null;
}

export interface Wystawienie {
  id: string;
  termin: string;
  dataWystawienia: string;
  okresOd: string;
  okresDo: string;
  wynik: string;
  fakturaId: string | null;
  fakturaNumer: string | null;
  brutto: string | null;
  waluta: string | null;
  uwaga: string | null;
  automat: boolean;
}

export interface Zmienna {
  kod: string;
  opis: string;
  przyklad: string;
}

export interface MetadaneCykliczne {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
  polaPozycji: MetadanePola[];
  ukladPozycji?: UkladZastosowany | null;
  katalog: boolean;
}

export function etykietaStatusu(status: string): string {
  switch (status) {
    case 'Roboczy':
      return $localize`nieuruchomiona`;
    case 'Aktywny':
      return $localize`aktywna`;
    case 'Wstrzymany':
      return $localize`wstrzymana`;
    case 'Zakonczony':
      return $localize`zakończona`;
    default:
      return status;
  }
}

export function etykietaTrybu(tryb: string): string {
  switch (tryb) {
    case 'Szkic':
      return $localize`szkic do sprawdzenia`;
    case 'Wystaw':
      return $localize`faktura wystawiona automatycznie`;
    case 'WystawIWyslij':
      return $localize`faktura wystawiona i wysłana e-mailem`;
    default:
      return tryb;
  }
}

export function etykietaWyniku(w: Wystawienie): string {
  switch (w.wynik) {
    case 'Szkic':
      return w.automat ? $localize`szkic` : $localize`szkic przygotowany ręcznie`;
    case 'Wystawiona':
      return $localize`wystawiona automatycznie`;
    case 'ZaleglySzkic':
      return $localize`szkic po terminie`;
    case 'Pominiety':
      return $localize`termin pominięty`;
    default:
      return w.wynik;
  }
}

export function etykietaRytmu(h: Pick<Harmonogram, 'czestotliwosc' | 'co'>): string {
  const co = h.co;
  switch (h.czestotliwosc) {
    case 'Tydzien':
      return co === 1 ? $localize`co tydzień` : $localize`co ${co} tyg.`;
    case 'Miesiac':
      return co === 1 ? $localize`co miesiąc` : $localize`co ${co} mies.`;
    case 'Kwartal':
      return co === 1 ? $localize`co kwartał` : $localize`co ${co} kw.`;
    case 'Rok':
      return co === 1 ? $localize`co rok` : $localize`co ${co} lata`;
    default:
      return h.czestotliwosc;
  }
}

/** Wartości nowego harmonogramu: co miesiąc od dziś, cena stała. Resztę uzupełnia serwer. */
export function noweDane(dzis: string): DaneHarmonogramu {
  return {
    czestotliwosc: 'Miesiac',
    co: 1,
    dataPoczatku: dzis,
    przesuniecie: 'Brak',
    okres: 'Biezacy',
    dataSprzedazy: 'DzienWystawienia',
    waluta: 'PLN',
    metodaLiczenia: 'OdNetto',
    mechanizmPodzielonejPlatnosci: false,
    pozycje: [nowaPozycja()],
  };
}

export function nowaPozycja(): PozycjaHarmonogramu {
  return { ilosc: '1', zrodloCeny: 'Stala' };
}

/** Pola ukryte układem firmy zachowują zapisane wartości; przepis bez podstawy zwolnienia nie ma sensu. */
export function scalDane(
  dotad: DaneHarmonogramu,
  naglowek: Record<string, unknown>,
  pozycje: PozycjaHarmonogramu[],
): DaneHarmonogramu {
  const wynik: DaneHarmonogramu = { ...dotad, ...naglowek, pozycje };
  return wynik.podstawaZwolnieniaKod ? wynik : { ...wynik, podstawaZwolnieniaPrzepis: null };
}

/** Odmowy harmonogramu mają własne wyjaśnienia; ogólne „brak uprawnień” albo „odśwież” nie mówi, co zrobić. */
export function opiszBlad(e: unknown): BladZSerwera {
  const b = mapujProblem(e, []);
  const tytul =
    e instanceof HttpErrorResponse ? (e.error as { title?: string } | null)?.title : null;
  return b.kod?.startsWith('cykliczne.') && tytul ? { ...b, komunikat: tytul } : b;
}

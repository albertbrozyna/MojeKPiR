import { AkcjaZasobu, MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export const EWIDENCJA_URL = '/api/v1/ewidencja-przychodow';
export const RYCZALT_URL = '/api/v1/ryczalt/okresy';

export interface MetadaneFormularzaRyczaltu {
  pola: MetadanePola[];
  uklad?: UkladZastosowany | null;
}

/** Zapis ewidencji przychodów: `kwoty` wg kodów stawek, `kolumny` wg stóp (klucz `12_5` = 12,5%). */
export interface WpisEwidencji {
  id: string;
  status: 'Roboczy' | 'Zaksiegowany';
  rodzaj: string;
  rok: number;
  lp: number | null;
  dataWpisu: string | null;
  dataPrzychodu: string;
  numerKsef: string | null;
  numerDowodu: string;
  identyfikatorKontrahenta: string | null;
  kwoty: Record<string, string>;
  kolumny: Record<string, string>;
  razem: string;
  uwagi: string | null;
  powiazanyWpisId: string | null;
  uzasadnienie: string | null;
}

export interface WpisZAkcjami {
  data: WpisEwidencji;
  _actions: AkcjaZasobu[];
}

export interface MiesiacEwidencji {
  rok: number;
  miesiac: number;
  zamkniety: boolean;
  szkice: number;
  zaksiegowane: number;
  przychod: string;
  uzasadnienie: string | null;
}

export interface PozycjaRyczaltu {
  stopa: string;
  przychod: string;
  odliczenia: string;
  podstawa: string;
  podatek: string;
}

export interface RyczaltOkresu {
  okres: string;
  status: string;
  wersja: number;
  ryczalt: string;
  pozycje: PozycjaRyczaltu[];
  ostrzezenia: string[];
  wersje: {
    wersja: number;
    zatwierdzonoO: string;
    ryczalt: string;
    uzasadnienie: string | null;
  }[];
  [pole: string]: unknown;
}

export interface RozliczenieRoczneRyczaltu {
  rok: number;
  przychod: string;
  straty: string;
  skladkiSpoleczne: string;
  skladkaZdrowotna: string;
  odliczenia: string;
  podstawa: string;
  podatek: string;
  nalezne: string;
  wplacono: string;
  doZaplaty: string;
  nadplata: string;
  termin: string;
  pozycje: PozycjaRyczaltu[];
  ostrzezenia: string[];
}

/** Stopa z API (`12.5`, `12_5`) → `12,5%`. */
export function etykietaStopy(stopa: string): string {
  const [calosci, ulamek = ''] = stopa.split(/[._]/);
  const bezZer = ulamek.replace(/0+$/, '');
  return `${calosci}${bezZer ? `,${bezZer}` : ''}%`;
}

/** Żądanie zapisu: puste kwoty są pomijane, bo API przyjmuje wyłącznie wartości. */
export function daneWpisu(dane: Record<string, unknown>): Record<string, unknown> {
  const kwoty = Object.entries((dane['kwoty'] ?? {}) as Record<string, unknown>);
  return {
    ...dane,
    zbiorczy: dane['zbiorczy'] ?? false,
    kwoty: Object.fromEntries(kwoty.filter(([, v]) => v !== null && v !== undefined && v !== '')),
  };
}

export function okresMiesiaca(m: { rok: number; miesiac: number }): string {
  return `${m.rok}-${String(m.miesiac).padStart(2, '0')}`;
}

export function komunikatOstrzezeniaRyczaltu(kod: string): string {
  switch (kod) {
    case 'ryczalt.ostrzezenie.zawieszenie':
      return $localize`Działalność była zawieszona przez cały okres — ryczałt za ten czas wpłaca się po wznowieniu, najpóźniej do 20 stycznia następnego roku.`;
    case 'ryczalt.ostrzezenie.ewidencja_otwarta':
      return $localize`Ewidencja za ten okres nie jest zamknięta albo ma szkice — ryczałt może się zmienić.`;
    case 'ryczalt.ostrzezenie.rok_w_toku':
      return $localize`Rok jeszcze trwa — to prognoza z danych do dziś.`;
    case 'ryczalt.ostrzezenie.limit':
      return $localize`Przychód poprzedniego roku przekroczył limit ryczałtu — sprawdź, czy ta forma nadal przysługuje.`;
    case 'ryczalt.ostrzezenie.limit_kwartalny':
      return $localize`Przychód poprzedniego roku przekroczył limit rozliczeń kwartalnych — sprawdź, czy nie trzeba płacić co miesiąc.`;
    case 'ryczalt.ostrzezenie.stan_poczatkowy':
      return $localize`Przychód ze stanu początkowego policzono według domyślnej stawki ryczałtu — sprawdź, czy jest właściwa.`;
    default:
      return kod;
  }
}

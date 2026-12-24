import type { MetadanePola } from '../../core/ui-engine/models';
import type { UkladZastosowany } from '../../core/uklady/uklad-model';

export interface ProblemKsef {
  kod: string;
  komunikat: string;
  blokuje: boolean;
}

/** Niezgodność pliku z wymogami KSeF albo schematem. */
export interface BladPlikuKsef {
  kod: string;
  komunikat: string;
  linia: number | null;
  pozycja: number | null;
  element: string | null;
}

export interface ObowiazekKsef {
  progSprzedazyRoku: string | null;
  rokProgu: number | null;
  progSprzedazyMiesiaca: string | null;
}

export interface SprawdzenieKsef {
  struktura: string;
  gotowa: boolean;
  problemy: ProblemKsef[];
  bledyPliku: BladPlikuKsef[];
  obowiazek: ObowiazekKsef | null;
}

/** Dane dokumentu zakupu odczytane z pliku — do uzupełnienia i zapisania przez użytkownika. */
export interface ZakupZKsef {
  struktura: string | null;
  typ: string;
  dane: Record<string, unknown> & { pozycje?: Record<string, unknown>[] | null };
  bruttoFaktury: string | null;
  uwagi: { kod: string; komunikat: string }[];
  bledyPliku: BladPlikuKsef[];
}

export interface PolaczenieKsef {
  wlaczona: boolean;
  atrapa: boolean;
  dozwoloneSrodowiska: string[];
  skonfigurowane: boolean;
  srodowisko: string | null;
  metoda: string | null;
  nip: string | null;
  status: string | null;
  opisBledu: string | null;
  podmiot: string | null;
  wazneDo: string | null;
}

export interface MetadaneKsef {
  polaczenie: MetadanePola[];
  ukladPolaczenia: UkladZastosowany | null;
}

export interface WynikZbiorczyKsef {
  zlecone: number;
  pominiete: { fakturaId: string; numer: string; kod: string; powod: string }[];
  wiecej: boolean;
}

export interface WysylkaKsef {
  id: string;
  fakturaId: string;
  numerFaktury: string;
  dataWystawienia: string;
  srodowisko: string;
  status: string;
  numerKsef: string | null;
  dataNadania: string | null;
  offline: boolean;
  proby: number;
  nastepnaProbaO: string | null;
  kodBledu: number | null;
  blad: string | null;
  adresWeryfikacji: string | null;
}

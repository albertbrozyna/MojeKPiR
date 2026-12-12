/** Edytor opcji typu pola sterowany JSON Schema z katalogu typów (`GET /pola-wlasne/typy`, ADR-046) — bez wiedzy o konkretnych typach. */

export type RodzajOpcji =
  'tekst' | 'liczba' | 'calkowita' | 'logiczna' | 'listaTekstow' | 'listaObiektow';

export interface DeskryptorOpcji {
  nazwa: string;
  etykieta: string;
  rodzaj: RodzajOpcji;
  wymagane: boolean;
  min: number | null;
  max: number | null;
  maxLength: number | null;
  /** Kolumny pozycji dla `listaObiektow`. */
  kolumny: DeskryptorOpcji[];
}

export type WierszOpcji = Record<string, string>;
export type StanOpcji = Record<string, string | boolean | WierszOpcji[]>;

const ETYKIETY: Record<string, string> = {
  min: 'Minimum',
  max: 'Maksimum',
  minItems: 'Minimalna liczba wyborów',
  maxItems: 'Maksymalna liczba wyborów',
  maxLength: 'Maksymalna długość',
  pattern: 'Wzorzec (wyrażenie regularne)',
  scale: 'Liczba miejsc po przecinku',
  waluty: 'Dozwolone waluty (kody po przecinku)',
  wartosci: 'Pozycje słownika',
  wartosc: 'Wartość',
  etykieta: 'Etykieta',
  encja: 'Encja docelowa',
};

interface Schemat {
  type?: string;
  properties?: Record<string, Schemat>;
  required?: string[];
  items?: Schemat;
  minimum?: number;
  maximum?: number;
  maxLength?: number;
}

function rodzaj(s: Schemat): RodzajOpcji | null {
  switch (s.type) {
    case 'string':
      return 'tekst';
    case 'number':
      return 'liczba';
    case 'integer':
      return 'calkowita';
    case 'boolean':
      return 'logiczna';
    case 'array':
      return s.items?.type === 'object' ? 'listaObiektow' : 'listaTekstow';
    default:
      return null;
  }
}

function deskryptor(nazwa: string, s: Schemat, wymagane: boolean): DeskryptorOpcji | null {
  const r = rodzaj(s);
  if (r === null) {
    return null;
  }
  return {
    nazwa,
    etykieta: ETYKIETY[nazwa] ?? nazwa,
    rodzaj: r,
    wymagane,
    min: s.minimum ?? null,
    max: s.maximum ?? null,
    maxLength: s.maxLength ?? null,
    kolumny: r === 'listaObiektow' ? deskryptory(s.items) : [],
  };
}

/** Płaska lista opisów pól opcji wyprowadzona ze schematu (typy nieobsługiwane są pomijane). */
export function deskryptory(schemat: unknown): DeskryptorOpcji[] {
  const s = (schemat ?? {}) as Schemat;
  const wymagane = new Set(s.required ?? []);
  return Object.entries(s.properties ?? {})
    .map(([nazwa, p]) => deskryptor(nazwa, p, wymagane.has(nazwa)))
    .filter((d): d is DeskryptorOpcji => d !== null);
}

export function pustyWiersz(kolumny: DeskryptorOpcji[]): WierszOpcji {
  return Object.fromEntries(kolumny.map((k) => [k.nazwa, '']));
}

/** Zapisane opcje definicji → stan formularza (teksty; listy tekstów jako „a, b”). */
export function stanZOpcji(opisy: DeskryptorOpcji[], opcje: unknown): StanOpcji {
  const zrodlo = (typeof opcje === 'object' && opcje !== null ? opcje : {}) as Record<
    string,
    unknown
  >;
  const stan: StanOpcji = {};
  for (const d of opisy) {
    const v = zrodlo[d.nazwa];
    switch (d.rodzaj) {
      case 'logiczna':
        stan[d.nazwa] = v === true;
        break;
      case 'listaTekstow':
        stan[d.nazwa] = Array.isArray(v) ? v.map(String).join(', ') : '';
        break;
      case 'listaObiektow':
        stan[d.nazwa] = Array.isArray(v)
          ? v.map((w) =>
              Object.fromEntries(
                d.kolumny.map((k) => [
                  k.nazwa,
                  String((w as Record<string, unknown>)[k.nazwa] ?? ''),
                ]),
              ),
            )
          : [];
        break;
      default:
        stan[d.nazwa] = v === undefined || v === null ? '' : String(v);
    }
  }
  return stan;
}

/** Stan formularza → opcje do wysłania (puste pola pomijane; `null`, gdy nic nie ustawiono). Walidację zakresów robi serwer. */
export function opcjeZeStanu(
  opisy: DeskryptorOpcji[],
  stan: StanOpcji,
): Record<string, unknown> | null {
  const wynik: Record<string, unknown> = {};
  for (const d of opisy) {
    const v = stan[d.nazwa];
    switch (d.rodzaj) {
      case 'logiczna':
        if (v === true) {
          wynik[d.nazwa] = true;
        }
        break;
      case 'listaTekstow': {
        const elementy = String(v ?? '')
          .split(',')
          .map((t) => t.trim())
          .filter((t) => t.length > 0);
        if (elementy.length > 0) {
          wynik[d.nazwa] = elementy;
        }
        break;
      }
      case 'listaObiektow': {
        const wiersze = ((v ?? []) as WierszOpcji[])
          .map((w) => Object.fromEntries(Object.entries(w).map(([k, t]) => [k, t.trim()])))
          .filter((w) => Object.values(w).some((t) => t !== ''));
        if (wiersze.length > 0) {
          wynik[d.nazwa] = wiersze;
        }
        break;
      }
      case 'liczba':
      case 'calkowita': {
        const tekst = String(v ?? '').trim();
        if (tekst !== '') {
          wynik[d.nazwa] = Number(tekst.replace(',', '.'));
        }
        break;
      }
      default: {
        const tekst = String(v ?? '').trim();
        if (tekst !== '') {
          wynik[d.nazwa] = tekst;
        }
      }
    }
  }
  return Object.keys(wynik).length > 0 ? wynik : null;
}

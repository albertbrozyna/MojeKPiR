/** Kontrakt API definicji pól własnych (`/api/v1/pola-wlasne/*`, ADR-046). */
export interface TypPola {
  klucz: string;
  nazwa: string;
  typUi: string;
  schematOpcji: unknown;
  schematWartosci: unknown;
  operatoryFiltra: string[];
  sortowalny: boolean;
}

export interface KatalogTypow {
  typy: TypPola[];
  encje: { klucz: string; nazwa: string }[];
  celeReferencji: string[];
}

export interface Definicja {
  id: string;
  typEncji: string;
  klucz: string;
  etykieta: string;
  typ: string;
  wymagane: boolean;
  domyslna: unknown;
  kolejnosc: number;
  grupa: string | null;
  opcje: unknown;
  wrazliwe: boolean;
  przeszukiwalne: boolean;
  zarchiwizowana: boolean;
}

/** Typy, dla których formularz oferuje wartość domyślną (pozostałe — brak, ustawiana wyłącznie przez API). */
export const TYPY_Z_DOMYSLNA = new Set([
  'text',
  'longtext',
  'email',
  'url',
  'integer',
  'decimal',
  'date',
  'bool',
  'choice',
]);

export const WZORZEC_KLUCZA = /^[a-z][a-z0-9_]{0,39}$/;

import type { UkladZastosowany } from '../uklady/uklad-model';

/** Kontrakt backend-driven UI (ADR-044); wartości pól `type` zgodne z `FieldTypes` backendu. */
export type TypPola =
  | 'text'
  | 'nip'
  | 'iban'
  | 'money'
  | 'decimal'
  | 'date'
  | 'enum'
  | 'lookup'
  | 'boolean'
  | 'textarea'
  | 'integer'
  | 'email'
  | 'url'
  | 'multienum'
  | 'slownik'
  | 'password'
  | 'file';

export interface OpcjaPola {
  value: string;
  label: string;
}

/** Warunek deklaratywny: `pole operator wartości` (eq, ne, in, notEmpty). */
export interface WarunekPola {
  field: string;
  operator: string;
  values: string[] | null;
}

export interface MetadanePola {
  name: string;
  type: TypPola;
  label: string;
  order: number;
  section: string | null;
  required: boolean;
  minLength: number | null;
  maxLength: number | null;
  min: number | null;
  max: number | null;
  pattern: string | null;
  options: OpcjaPola[] | null;
  lookupSource: string | null;
  visible: boolean;
  editable: boolean;
  visibleWhen: WarunekPola | null;
  requiredWhen: WarunekPola | null;
}

export interface MetadaneKolumny {
  name: string;
  label: string;
  type: TypPola;
  order: number;
  sortable: boolean;
  sortKey: string | null;
  format: string | null;
  /** Etykiety wartości kolumny (np. statusu) z serwera; brak = wartość wyświetlana wprost. */
  options?: OpcjaPola[] | null;
}

export interface MetadaneFiltra {
  name: string;
  label: string;
  type: TypPola;
  options: OpcjaPola[] | null;
}

export interface MetadaneListy {
  columns: MetadaneKolumny[];
  filters: MetadaneFiltra[];
  sorts: string[];
  /** Układ zastosowany przez serwer (ADR-062); `null`/brak = układ domyślny. */
  uklad?: UkladZastosowany | null;
}

export interface AkcjaZasobu {
  id: string;
  label: string;
  method: string;
  href: string;
  enabled: boolean;
  disabledReason: string | null;
  /** Dostosowania serwera (ADR-047); brak = domyślny wygląd. Kolejność jest już zastosowana w tablicy. */
  order?: number | null;
  group?: string | null;
  icon?: string | null;
  confirm?: string | null;
  shortcut?: string | null;
  style?: string | null;
}

export interface OdpowiedzZAkcjami<T> {
  data: T;
  _actions: AkcjaZasobu[];
}

export interface StronaKursorowa<T> {
  items: T[];
  nextCursor: string | null;
}

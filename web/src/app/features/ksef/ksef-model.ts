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

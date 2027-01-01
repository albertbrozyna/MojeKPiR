const PREFIKS = 'mkp.lista.';

/** Typy filtrów, które mogą zostać w przeglądarce na stałe. Wpisany tekst (nazwisko, NIP) pamięta tylko otwarta karta. */
const TRWALE = new Set(['boolean', 'enum', 'multienum', 'date', 'integer']);

export interface OpisFiltra {
  readonly name: string;
  readonly type: string;
}

type Wartosci = Record<string, unknown>;

export function odczytajFiltry(lista: string, filtry: readonly OpisFiltra[]): Wartosci {
  const klucz = PREFIKS + lista;
  // Ponowny zapis usuwa teksty zapamiętane przez wcześniejsze wersje programu.
  const trwale = tylkoTrwale(odczyt(() => localStorage, klucz) ?? {}, filtry);
  zapis(() => localStorage, klucz, trwale);
  return odczyt(() => sessionStorage, klucz) ?? trwale;
}

export function zapiszFiltry(
  lista: string,
  filtry: readonly OpisFiltra[],
  wartosci: Wartosci,
): void {
  const klucz = PREFIKS + lista;
  zapis(() => sessionStorage, klucz, wartosci);
  zapis(() => localStorage, klucz, tylkoTrwale(wartosci, filtry));
}

/** Wołane przy zmianie użytkownika. */
export function zapomnijFiltryKarty(): void {
  try {
    Object.keys(sessionStorage)
      .filter((k) => k.startsWith(PREFIKS))
      .forEach((k) => sessionStorage.removeItem(k));
  } catch {
    // Zablokowany magazyn przeglądarki: nie ma czego usuwać.
  }
}

function tylkoTrwale(wartosci: Wartosci, filtry: readonly OpisFiltra[]): Wartosci {
  const nazwy = new Set(filtry.filter((f) => TRWALE.has(f.type)).map((f) => f.name));
  return Object.fromEntries(Object.entries(wartosci).filter(([nazwa]) => nazwy.has(nazwa)));
}

function odczyt(magazyn: () => Storage, klucz: string): Wartosci | null {
  try {
    const wartosc: unknown = JSON.parse(magazyn().getItem(klucz) ?? 'null');
    return typeof wartosc === 'object' && wartosc !== null ? (wartosc as Wartosci) : null;
  } catch {
    return null;
  }
}

function zapis(magazyn: () => Storage, klucz: string, wartosci: Wartosci): void {
  try {
    if (Object.keys(wartosci).length > 0) {
      magazyn().setItem(klucz, JSON.stringify(wartosci));
    } else {
      magazyn().removeItem(klucz);
    }
  } catch {
    // Brak dostępu do magazynu (tryb prywatny) — zapamiętane filtry są opcjonalne.
  }
}

import { KolumnaRaportu, Komorka } from '../../core/raporty/raporty.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

const KWOTA = new KwotaPipe();
const DATA = new DataPipe();

/** Formatowanie komórki wg typu kolumny (kwoty z dwoma miejscami, liczby wg ustawień pl-PL, wartości logiczne jako Tak/Nie). */
export function formatujKomorke(kolumna: KolumnaRaportu, wartosc: Komorka | undefined): string {
  if (wartosc === null || wartosc === undefined) {
    return '';
  }
  switch (kolumna.typ) {
    case 'money':
      return typeof wartosc === 'number'
        ? wartosc.toLocaleString('pl-PL', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2,
            useGrouping: true,
          })
        : String(wartosc);
    case 'number':
    case 'whole':
      return typeof wartosc === 'number'
        ? wartosc.toLocaleString('pl-PL', { maximumFractionDigits: 6 })
        : String(wartosc);
    case 'bool':
      return wartosc ? $localize`Tak` : $localize`Nie`;
    case 'date':
      return DATA.transform(String(wartosc));
    default:
      return kolumna.klucz.startsWith('pole.')
        ? formatujPoleWlasne(String(wartosc))
        : String(wartosc);
  }
}

/**
 * Pola własne przychodzą z raportu jako tekst (serwer nie podaje ich typu — BACKLOG O-31-1): kwotę „1000.00 PLN”
 * i datę „RRRR-MM-DD” pokazujemy w formacie polskim, resztę bez zmian.
 */
function formatujPoleWlasne(tekst: string): string {
  const kwota = /^(-?\d+(?:\.\d+)?) ([A-Z]{3})$/.exec(tekst);
  if (kwota) {
    return KWOTA.transform(kwota[1], kwota[2]);
  }
  return /^\d{4}-\d{2}-\d{2}$/.test(tekst) ? DATA.transform(tekst) : tekst;
}

export const LICZBOWE: readonly string[] = ['money', 'number', 'whole'];

export interface Sortowanie {
  kolumna: number;
  malejaco: boolean;
}

const PORZADEK = new Intl.Collator('pl', { numeric: true, sensitivity: 'base' });

/** Wiersze zawierające frazę (w postaci widocznej na ekranie), w podanej kolejności; puste wartości zawsze na końcu. Nie zmienia danych wejściowych. */
export function widoczneWiersze(
  kolumny: KolumnaRaportu[],
  wiersze: Komorka[][],
  fraza: string,
  sortowanie: Sortowanie | null,
): Komorka[][] {
  // „12000” i „12 000” to ta sama liczba, a spacje w kwotach są nierozdzielające.
  const uprosc = (t: string) =>
    t
      .replace(/\s+/g, ' ')
      .replace(/(\d) (?=\d)/g, '$1')
      .toLocaleLowerCase('pl');
  const szukane = uprosc(fraza.trim());
  const wynik = szukane
    ? wiersze.filter((w) =>
        kolumny.some((k, i) => uprosc(formatujKomorke(k, w[i])).includes(szukane)),
      )
    : [...wiersze];
  if (!sortowanie) {
    return wynik;
  }
  const { kolumna, malejaco } = sortowanie;
  const pusta = (v: Komorka | undefined) => v === null || v === undefined || v === '';
  return wynik.sort((a, b) => {
    const [x, y] = [a[kolumna], b[kolumna]];
    if (pusta(x) || pusta(y)) {
      return Number(pusta(x)) - Number(pusta(y));
    }
    const roznica =
      typeof x === 'number' && typeof y === 'number'
        ? x - y
        : PORZADEK.compare(String(x), String(y));
    return malejaco ? -roznica : roznica;
  });
}

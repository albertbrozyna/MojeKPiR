import { HttpErrorResponse } from '@angular/common/http';
import { Spis } from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';

/** Akcje spisu obsługiwane przez sam ekran (formularz, okno dat zatwierdzenia, nawigacja) — pozostałe `_actions` renderuje pasek akcji. */
export const AKCJE_EKRANU_SPISU: ReadonlySet<string> = new Set([
  'edytuj',
  'usun',
  'zatwierdz',
  'otworz',
  'wpisz-do-ksiegi',
]);

/** Domyślna przyczyna nowego spisu, o ile występuje w słowniku reguł (opcje pola `przyczyna`); inaczej użytkownik wybiera sam. */
const DOMYSLNA_PRZYCZYNA = 'koniec_roku';

/** Pozycja w edycji: stały klucz (śledzenie formularza przy dodawaniu/usuwaniu) i wartości początkowe. */
export interface PozycjaWEdycji {
  klucz: number;
  wartosci: Record<string, unknown>;
}

export function etykietaStatusuSpisu(status: string): string {
  return status === 'Zatwierdzony' ? $localize`Zatwierdzony` : $localize`Roboczy`;
}

/** Wartości początkowe nagłówka nowego spisu; pomniejszenia domyślnie 0 (pola z wartością domyślną w metadanych). */
export function wartosciNowegoSpisu(dzis: string, pola: MetadanePola[]): Record<string, unknown> {
  const przyczyna = pola
    .find((p) => p.name === 'przyczyna')
    ?.options?.some((o) => o.value === DOMYSLNA_PRZYCZYNA)
    ? DOMYSLNA_PRZYCZYNA
    : '';
  return {
    przyczyna,
    dataSpisu: dzis,
    pomniejszenieArt22p: '0',
    pomniejszenieNieuregulowane: '0',
  };
}

export function wartosciNowejPozycji(): Record<string, unknown> {
  return { obcy: false, pozaZakladem: false };
}

/** Wartości nagłówka z odczytanego spisu (formularz bierze pola po nazwach z metadanych). */
export function wartosciSpisu(s: Spis): Record<string, unknown> {
  return { ...s, pozycje: undefined };
}

/** Payload `DaneSpisuZNaturyDto`: nagłówek z formularza, pozycje z formularzy pozycji; puste pomniejszenia → 0 (pola niepuste w API). */
export function daneSpisu(
  naglowek: Record<string, unknown>,
  pozycje: Record<string, unknown>[],
): Record<string, unknown> {
  return {
    ...naglowek,
    pomniejszenieArt22p: naglowek['pomniejszenieArt22p'] ?? '0',
    pomniejszenieNieuregulowane: naglowek['pomniejszenieNieuregulowane'] ?? '0',
    pozycje,
  };
}

const KLUCZ_POZYCJI = /(?:^|\.)pozycje\[(\d+)\]\.(.+)$/i;

/**
 * Rozdziela błędy walidacji serwera (ProblemDetails) na nagłówek i pozycje: klucze `pozycje[i].pole` trafiają do formularza pozycji `i`
 * (nazwa pola dopasowana do metadanych pozycji), pozostałe — do nagłówka.
 */
export function rozdzielBledy(
  err: unknown,
  polaNaglowka: string[],
  polaPozycji: string[],
): { naglowek: BladZSerwera; pozycje: Record<number, BladZSerwera> } {
  const http = err instanceof HttpErrorResponse ? err : null;
  const body = (http?.error ?? {}) as { errors?: Record<string, string[]> };
  const reszta: Record<string, string[]> = {};
  const pozycje: Record<number, BladZSerwera> = {};
  for (const [klucz, komunikaty] of Object.entries(body.errors ?? {})) {
    const m = KLUCZ_POZYCJI.exec(klucz);
    if (!m) {
      reszta[klucz] = komunikaty;
      continue;
    }
    const nr = Number(m[1]);
    const pole = polaPozycji.find((p) => p.toLowerCase() === (m[2] ?? '').toLowerCase());
    const blad = (pozycje[nr] ??= {
      status: http?.status ?? 0,
      komunikat: '',
      kod: null,
      traceId: null,
      bledyPol: {},
      bledyOgolne: [],
    });
    if (pole) {
      blad.bledyPol[pole] = komunikaty;
    } else {
      blad.bledyOgolne.push(...komunikaty);
    }
  }
  const naglowek = http
    ? mapujProblem(
        new HttpErrorResponse({
          error: { ...(http.error as object), errors: reszta },
          status: http.status,
          statusText: http.statusText,
        }),
        polaNaglowka,
      )
    : mapujProblem(err, polaNaglowka);
  return { naglowek, pozycje };
}

/** Pola tylko do odczytu, gdy spisu nie wolno zmieniać (zatwierdzony albo brak akcji `edytuj`) — serwer i tak odrzuci zmianę. */
export function tylkoDoOdczytu(pola: MetadanePola[]): MetadanePola[] {
  return pola.map((p) => ({ ...p, editable: false }));
}

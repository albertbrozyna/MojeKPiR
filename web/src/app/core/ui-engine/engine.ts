import { HttpErrorResponse } from '@angular/common/http';
import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { MetadanePola, WarunekPola } from './models';

type Wartosci = Record<string, unknown>;

function jakoTekst(v: unknown): string {
  if (v === null || v === undefined) {
    return '';
  }
  return typeof v === 'string' ? v : String(v);
}

/** Wartość pola po ścieżce z kropką (`adres.ulica`) — formularz jest płaski, ale payload zagnieżdżony. */
export function ewaluujWarunek(warunek: WarunekPola | null, wartosci: Wartosci): boolean {
  if (warunek === null) {
    return true;
  }
  const aktualna = jakoTekst(wartosci[warunek.field]);
  const oczekiwane = warunek.values ?? [];
  switch (warunek.operator) {
    case 'eq':
      return oczekiwane.length > 0 && aktualna === oczekiwane[0];
    case 'ne':
      return !oczekiwane.includes(aktualna);
    case 'in':
      return oczekiwane.includes(aktualna);
    case 'notEmpty':
      return aktualna.trim().length > 0;
    default:
      // Nieznany operator: nie ukrywamy pola i nie wymuszamy wymagalności (backend rozstrzyga).
      return false;
  }
}

export function czyWidoczne(pole: MetadanePola, wartosci: Wartosci): boolean {
  return pole.visible && (pole.visibleWhen === null || ewaluujWarunek(pole.visibleWhen, wartosci));
}

export function czyWymagane(pole: MetadanePola, wartosci: Wartosci): boolean {
  return (
    czyWidoczne(pole, wartosci) &&
    (pole.required || (ewaluujWarunek(pole.requiredWhen, wartosci) && pole.requiredWhen !== null))
  );
}

/** Walidator UX z metadanych (backend pozostaje źródłem prawdy). Wymagalność liczona dynamicznie z całego formularza. */
export function walidatorPola(pole: MetadanePola, wartosci: () => Wartosci): ValidatorFn {
  const wzorzec = pole.pattern ? new RegExp(pole.pattern) : null;
  return (control: AbstractControl): ValidationErrors | null => {
    if (!czyWidoczne(pole, wartosci())) {
      return null;
    }
    const tekst = jakoTekst(control.value).trim();
    const bledy: ValidationErrors = {};
    if (tekst.length === 0) {
      return czyWymagane(pole, wartosci()) && pole.type !== 'boolean' ? { required: true } : null;
    }
    if (pole.maxLength !== null && tekst.length > pole.maxLength) {
      bledy['maxlength'] = { requiredLength: pole.maxLength, actualLength: tekst.length };
    }
    if (pole.minLength !== null && tekst.length < pole.minLength) {
      bledy['minlength'] = { requiredLength: pole.minLength, actualLength: tekst.length };
    }
    if (wzorzec !== null && !wzorzec.test(tekst)) {
      bledy['pattern'] = true;
    }
    if (pole.type === 'decimal' || pole.type === 'money') {
      const liczba = Number(tekst.replace(',', '.'));
      if (Number.isNaN(liczba)) {
        bledy['number'] = true;
      } else {
        if (pole.min !== null && liczba < pole.min) {
          bledy['min'] = { min: pole.min };
        }
        if (pole.max !== null && liczba > pole.max) {
          bledy['max'] = { max: pole.max };
        }
      }
    }
    if (pole.type === 'nip' && !czyPoprawnyNip(tekst)) {
      bledy['nip'] = true;
    }
    return Object.keys(bledy).length > 0 ? bledy : null;
  };
}

/** Suma kontrolna NIP — wyłącznie podpowiedź UX (walidacja właściwa po stronie serwera). */
export function czyPoprawnyNip(wartosc: string): boolean {
  const cyfry = wartosc.replace(/[\s-]/g, '');
  if (!/^\d{10}$/.test(cyfry)) {
    return false;
  }
  const wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];
  const suma = wagi.reduce((s, w, i) => s + w * Number(cyfry[i]), 0) % 11;
  return suma !== 10 && suma === Number(cyfry[9]);
}

/**
 * Buduje payload z płaskich wartości formularza: ścieżki z kropką → obiekty zagnieżdżone,
 * puste teksty → null, `money` → string z kropką („12,50” → „12.50”), `decimal` → liczba JSON,
 * ukryte pola pomijane (nie wysyłamy wartości, których użytkownik nie widzi).
 */
export function zbudujPayload(pola: MetadanePola[], wartosci: Wartosci): Record<string, unknown> {
  const wynik: Record<string, unknown> = {};
  for (const pole of pola) {
    if (!czyWidoczne(pole, wartosci)) {
      continue;
    }
    const surowa = wartosci[pole.name];
    let wartosc: unknown;
    if (pole.type === 'boolean') {
      wartosc = surowa === true;
    } else {
      const tekst = jakoTekst(surowa).trim();
      if (tekst === '') {
        wartosc = null;
      } else if (pole.type === 'money') {
        wartosc = tekst.replace(',', '.');
      } else if (pole.type === 'decimal') {
        wartosc = Number(tekst.replace(',', '.'));
      } else if (pole.type === 'nip') {
        wartosc = tekst.replace(/[\s-]/g, '');
      } else {
        wartosc = tekst;
      }
    }
    ustawSciezke(wynik, pole.name, wartosc);
  }
  return przytnijPusteObiekty(wynik);
}

/** Zagnieżdżony obiekt, którego wszystkie wartości są puste (null), staje się `null` (np. nieuzupełniony adres). */
function przytnijPusteObiekty(obiekt: Record<string, unknown>): Record<string, unknown> {
  for (const [klucz, wartosc] of Object.entries(obiekt)) {
    if (typeof wartosc === 'object' && wartosc !== null) {
      const przyciety = przytnijPusteObiekty(wartosc as Record<string, unknown>);
      obiekt[klucz] = Object.values(przyciety).every((v) => v === null) ? null : przyciety;
    }
  }
  return obiekt;
}

function ustawSciezke(cel: Record<string, unknown>, sciezka: string, wartosc: unknown): void {
  const czesci = sciezka.split('.');
  let obiekt = cel;
  for (const czesc of czesci.slice(0, -1)) {
    const kolejny = obiekt[czesc];
    obiekt = (
      typeof kolejny === 'object' && kolejny !== null ? kolejny : (obiekt[czesc] = {})
    ) as Record<string, unknown>;
  }
  obiekt[czesci.at(-1) ?? sciezka] = wartosc;
}

/** Spłaszcza zasób (zagnieżdżony JSON) do wartości formularza po nazwach pól z kropką. */
export function splaszcz(zasob: unknown, pola: MetadanePola[]): Wartosci {
  const wynik: Wartosci = {};
  for (const pole of pola) {
    let biezacy: unknown = zasob;
    for (const czesc of pole.name.split('.')) {
      biezacy =
        typeof biezacy === 'object' && biezacy !== null ? (biezacy as Wartosci)[czesc] : undefined;
    }
    wynik[pole.name] = pole.type === 'boolean' ? biezacy === true : (biezacy ?? '');
  }
  return wynik;
}

export interface BladZSerwera {
  status: number;
  komunikat: string;
  kod: string | null;
  traceId: string | null;
  bledyPol: Record<string, string[]>;
  /** Błędy, których nie dało się dopasować do żadnego pola (pokazywane ogólnie). */
  bledyOgolne: string[];
}

/** Mapuje ProblemDetails (RFC 9457) na błędy pól; klucze dopasowywane bez względu na wielkość liter i ostatni segment ścieżki. */
export function mapujProblem(err: unknown, nazwyPol: string[]): BladZSerwera {
  const http = err instanceof HttpErrorResponse ? err : null;
  const body = (http?.error ?? {}) as {
    title?: string;
    detail?: string;
    code?: string;
    traceId?: string;
    errors?: Record<string, string[]>;
  };
  const bledyPol: Record<string, string[]> = {};
  const bledyOgolne: string[] = [];
  for (const [klucz, komunikaty] of Object.entries(body.errors ?? {})) {
    const dopasowane =
      nazwyPol.find((n) => n.toLowerCase() === klucz.toLowerCase()) ??
      nazwyPol.find(
        (n) => n.split('.').pop()?.toLowerCase() === klucz.split('.').pop()?.toLowerCase(),
      );
    if (dopasowane) {
      bledyPol[dopasowane] = komunikaty;
    } else {
      bledyOgolne.push(...komunikaty);
    }
  }
  const status = http?.status ?? 0;
  const komunikat =
    status === 409 || status === 412 || status === 428
      ? 'Dane zostały zmienione w międzyczasie lub kolidują z istniejącymi. Odśwież i spróbuj ponownie.'
      : status === 403
        ? 'Brak uprawnień do tej operacji.'
        : status === 429
          ? 'Zbyt wiele prób. Spróbuj ponownie za chwilę.'
          : (body.detail ?? body.title ?? 'Operacja nie powiodła się.');
  return {
    status,
    komunikat,
    kod: body.code ?? null,
    traceId: body.traceId ?? null,
    bledyPol,
    bledyOgolne,
  };
}

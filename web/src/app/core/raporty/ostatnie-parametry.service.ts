import { Injectable, computed, inject } from '@angular/core';
import { SessionService } from '../auth/session.service';
import { OpisRaportu, ParametrRaportu, WartosciParametrow } from './raporty.service';

const PREFIKS = 'mkp.raporty.';

/**
 * Ostatnie parametry raportu, osobno dla użytkownika i firmy. W przeglądarce zostają tylko okresy, wybory z list i liczby raportów wbudowanych;
 * teksty (nazwiska, NIP) i filtry raportów własnych (mogą dotyczyć pól wrażliwych) pamiętamy wyłącznie do odświeżenia strony.
 */
@Injectable({ providedIn: 'root' })
export class OstatnieParametry {
  private readonly sesja = inject(SessionService);
  private readonly pamiec = new Map<string, WartosciParametrow>();
  private readonly kontekst = computed(() => {
    const k = this.sesja.kontekst();
    return `${k?.userId ?? ''}.${k?.activeFirm?.id ?? ''}.`;
  });

  odczytaj(raport: OpisRaportu): WartosciParametrow {
    const klucz = this.klucz(raport);
    const zapisane = this.pamiec.get(klucz) ?? zMagazynu(klucz);
    const znane = new Set(raport.parametry.map((p) => p.nazwa));
    return Object.fromEntries(Object.entries(zapisane).filter(([nazwa]) => znane.has(nazwa)));
  }

  zapisz(raport: OpisRaportu, wartosci: WartosciParametrow): void {
    const klucz = this.klucz(raport);
    // Puste też zapamiętujemy — inaczej wyczyszczone pole wróciłoby do wartości domyślnej.
    const pelne = Object.fromEntries(
      raport.parametry.map((p) => [p.nazwa, wartosci[p.nazwa] ?? '']),
    );
    this.pamiec.set(klucz, pelne);
    const trwale = raport.parametry.filter((p) => trwaly(raport, p));
    try {
      if (trwale.length > 0) {
        localStorage.setItem(
          klucz,
          JSON.stringify(Object.fromEntries(trwale.map((p) => [p.nazwa, pelne[p.nazwa]]))),
        );
      }
    } catch {
      // Zablokowany magazyn przeglądarki: parametry działają do odświeżenia strony.
    }
  }

  zapomnij(raport: OpisRaportu): void {
    const klucz = this.klucz(raport);
    this.pamiec.delete(klucz);
    try {
      localStorage.removeItem(klucz);
    } catch {
      // Jak wyżej.
    }
  }

  private klucz(raport: OpisRaportu): string {
    return PREFIKS + this.kontekst() + raport.kod;
  }
}

function trwaly(raport: OpisRaportu, p: ParametrRaportu): boolean {
  return p.typ !== 'text' && !(raport.wlasny && p.nazwa.startsWith('filtr'));
}

function zMagazynu(klucz: string): WartosciParametrow {
  try {
    const wartosc: unknown = JSON.parse(localStorage.getItem(klucz) ?? '{}');
    return typeof wartosc === 'object' && wartosc !== null
      ? Object.fromEntries(
          Object.entries(wartosc).filter((e): e is [string, string] => typeof e[1] === 'string'),
        )
      : {};
  } catch {
    return {};
  }
}

import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type Tryb = 'systemowy' | 'jasny' | 'ciemny';

/** Palety z `styles.scss`; `kolor` to próbka w menu. */
export const PALETY = [
  { kod: 'las', nazwa: $localize`Las`, kolor: '#0e6e5c' },
  { kod: 'granat', nazwa: $localize`Granat`, kolor: '#2f51a3' },
  { kod: 'sliwka', nazwa: $localize`Śliwka`, kolor: '#7d3c78' },
  { kod: 'miedz', nazwa: $localize`Miedź`, kolor: '#a24a1e' },
] as const;

export type Paleta = (typeof PALETY)[number]['kod'];

const TRYBY: readonly Tryb[] = ['systemowy', 'jasny', 'ciemny'];
const KLUCZ = 'mkp.wyglad';

/** Kolory i tryb jasny/ciemny. Wybór zostaje w tej przeglądarce (sama preferencja, bez danych użytkownika), więc działa też przed logowaniem. */
@Injectable({ providedIn: 'root' })
export class WygladService {
  private readonly dokument = inject(DOCUMENT);
  private readonly _tryb = signal<Tryb>('systemowy');
  private readonly _paleta = signal<Paleta>('las');

  readonly tryb = this._tryb.asReadonly();
  readonly paleta = this._paleta.asReadonly();

  constructor() {
    const zapis = odczytaj();
    this._tryb.set(TRYBY.find((t) => t === zapis['tryb']) ?? 'systemowy');
    this._paleta.set(PALETY.find((p) => p.kod === zapis['paleta'])?.kod ?? 'las');
    this.zastosuj();
  }

  ustaw(zmiana: { tryb?: Tryb; paleta?: Paleta }): void {
    this._tryb.update((t) => zmiana.tryb ?? t);
    this._paleta.update((p) => zmiana.paleta ?? p);
    this.zastosuj();
    try {
      localStorage.setItem(KLUCZ, JSON.stringify({ tryb: this._tryb(), paleta: this._paleta() }));
    } catch {
      // Zablokowany magazyn przeglądarki: wybór działa do odświeżenia strony.
    }
  }

  private zastosuj(): void {
    const dane = this.dokument.documentElement.dataset;
    dane['tryb'] = this._tryb();
    dane['paleta'] = this._paleta();
  }
}

function odczytaj(): Record<string, unknown> {
  try {
    const wartosc: unknown = JSON.parse(localStorage.getItem(KLUCZ) ?? '{}');
    return typeof wartosc === 'object' && wartosc !== null ? { ...wartosc } : {};
  } catch {
    return {};
  }
}

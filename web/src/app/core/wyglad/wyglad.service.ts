import { HttpClient } from '@angular/common/http';
import { DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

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
const ADRES = '/api/v1/wyglad';

/** Wybór zapisany na koncie (`null` = brak wyboru) i domyślna paleta bieżącej firmy. */
interface WygladKonta {
  tryb: string | null;
  paleta: string | null;
  paletaFirmy: string | null;
  mozeZmienicFirme: boolean;
}

/**
 * Kolory i tryb jasny/ciemny. Ostatni wygląd zostaje w przeglądarce (bez danych użytkownika), więc działa też przed logowaniem.
 * Po zalogowaniu obowiązuje wybór z konta, potem paleta firmy, a na końcu zapis przeglądarki.
 */
@Injectable({ providedIn: 'root' })
export class WygladService {
  private readonly dokument = inject(DOCUMENT);
  private readonly http = inject(HttpClient);
  private readonly _tryb = signal<Tryb>('systemowy');
  private readonly _paleta = signal<Paleta>('las');

  readonly tryb = this._tryb.asReadonly();
  readonly paleta = this._paleta.asReadonly();

  private readonly konto = signal<WygladKonta | null>(null);
  readonly paletaFirmy = computed(() => znanaPaleta(this.konto()?.paletaFirmy));
  /** Użytkownik nie wybrał palety, więc widzi domyślną paletę firmy. */
  readonly jakWFirmie = computed(
    () => this.paletaFirmy() !== null && znanaPaleta(this.konto()?.paleta) === null,
  );
  readonly mozeZmienicFirme = computed(() => this.konto()?.mozeZmienicFirme === true);

  constructor() {
    const zapis = odczytaj();
    this._tryb.set(znanyTryb(zapis['tryb']) ?? 'systemowy');
    this._paleta.set(znanaPaleta(zapis['paleta']) ?? 'las');
    this.zastosuj();
  }

  /** Po zalogowaniu i zmianie firmy. Błąd zostawia dotychczasowy wygląd. */
  async wczytaj(): Promise<void> {
    try {
      const konto = await firstValueFrom(this.http.get<WygladKonta>(ADRES));
      this.konto.set(konto);
      this.pokaz(znanyTryb(konto.tryb), znanaPaleta(konto.paleta) ?? this.paletaFirmy());
    } catch {
      this.konto.set(null);
    }
  }

  /** `paleta: null` wraca do palety firmy. Zmiana jest widoczna od razu; nieudany zapis na koncie zostawia ją w tej przeglądarce. */
  async ustaw(zmiana: { tryb?: Tryb; paleta?: Paleta | null }): Promise<void> {
    const paleta = zmiana.paleta === null ? this.paletaFirmy() : (zmiana.paleta ?? null);
    this.pokaz(zmiana.tryb ?? null, paleta);
    const konto = this.konto();
    if (!konto) {
      return;
    }
    const nowe = {
      tryb: zmiana.tryb ?? konto.tryb,
      paleta: zmiana.paleta === undefined ? konto.paleta : zmiana.paleta,
    };
    this.konto.set({ ...konto, ...nowe });
    await firstValueFrom(this.http.put(ADRES, nowe)).catch(() => undefined);
  }

  /** Bieżąca paleta staje się domyślną firmy albo domyślna znika (`null`). Zwraca, czy się udało. */
  async ustawFirme(paleta: Paleta | null): Promise<boolean> {
    try {
      await firstValueFrom(this.http.put(`${ADRES}/firma`, { paleta }));
    } catch {
      return false;
    }
    this.konto.update((k) => (k ? { ...k, paletaFirmy: paleta } : k));
    return true;
  }

  private pokaz(tryb: Tryb | null, paleta: Paleta | null): void {
    this._tryb.update((t) => tryb ?? t);
    this._paleta.update((p) => paleta ?? p);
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

function znanyTryb(kod: unknown): Tryb | null {
  return TRYBY.find((t) => t === kod) ?? null;
}

/** Palety usuniętej albo z nowszej wersji programu nie da się pokazać, więc liczy się jak brak wyboru. */
function znanaPaleta(kod: unknown): Paleta | null {
  return PALETY.find((p) => p.kod === kod)?.kod ?? null;
}

function odczytaj(): Record<string, unknown> {
  try {
    const wartosc: unknown = JSON.parse(localStorage.getItem(KLUCZ) ?? '{}');
    return typeof wartosc === 'object' && wartosc !== null ? { ...wartosc } : {};
  } catch {
    return {};
  }
}

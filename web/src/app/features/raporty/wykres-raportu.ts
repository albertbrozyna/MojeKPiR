import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { WynikRaportu } from '../../core/raporty/raporty.service';
import { formatujKomorke } from './format-raportu';

const MAKS_KATEGORII = 36;
const MAKS_SERII = 3;

export interface SeriaWykresu {
  nazwa: string;
  wartosci: number[];
  opisy: string[];
}
export interface DaneWykresu {
  kategorie: string[];
  serie: SeriaWykresu[];
  /** Kategorie i serie, które są tylko w tabeli. */
  pominieteKategorie: number;
  pominieteSerie: number;
}

/** Dane wykresu z wyniku raportu; `null`, gdy nie ma czego porównać (brak podpowiedzi, mniej niż dwie kategorie, same zera). */
export function daneWykresu(wynik: WynikRaportu): DaneWykresu | null {
  const indeksy = (klucze: string[]) =>
    klucze.map((k) => wynik.kolumny.findIndex((x) => x.klucz === k)).filter((i) => i >= 0);
  const kategorie = indeksy(wynik.wykres?.kategorie ?? []);
  const wszystkie = indeksy(wynik.wykres?.serie ?? []);
  const wiersze = wynik.wiersze.slice(0, MAKS_KATEGORII);
  const opis = (i: number, wiersz: WynikRaportu['wiersze'][number]) => {
    const kolumna = wynik.kolumny[i];
    return kolumna ? formatujKomorke(kolumna, wiersz[i]) : '';
  };
  const serie = wszystkie.slice(0, MAKS_SERII).map((i) => ({
    nazwa: wynik.kolumny[i]?.etykieta ?? '',
    wartosci: wiersze.map((w) => (typeof w[i] === 'number' ? w[i] : 0)),
    opisy: wiersze.map((w) => opis(i, w)),
  }));
  if (
    kategorie.length === 0 ||
    wiersze.length < 2 ||
    !serie.some((s) => s.wartosci.some((v) => v !== 0))
  ) {
    return null;
  }
  return {
    kategorie: wiersze.map((w) =>
      kategorie
        .map((i) => opis(i, w))
        .filter(Boolean)
        .join(' · '),
    ),
    serie,
    pominieteKategorie: wynik.wiersze.length - wiersze.length,
    pominieteSerie: wszystkie.length - serie.length,
  };
}

/** Okrągłe wartości osi obejmujące zero i cały zakres danych. */
export function osWartosci(min: number, max: number): number[] {
  const [dol, gora] = [Math.min(0, min), Math.max(0, max)];
  const surowy = (gora - dol || 1) / 4;
  const rzad = 10 ** Math.floor(Math.log10(surowy));
  const krok = ([1, 2, 5, 10].find((m) => m * rzad >= surowy) ?? 10) * rzad;
  const od = Math.floor(dol / krok);
  const ile = Math.ceil(gora / krok) - od;
  return Array.from({ length: ile + 1 }, (_, i) => Number(((od + i) * krok).toPrecision(12)));
}

/**
 * Wykres słupkowy wyniku raportu bez zewnętrznej biblioteki. Okresy — słupki pionowe, długie nazwy — poziome z wartością przy słupku.
 * Dla czytników ekranu jest opisem; dokładne liczby zawsze niesie tabela pod spodem.
 */
@Component({
  selector: 'mkp-wykres-raportu',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (dane(); as d) {
      <figure>
        @if (d.serie.length > 1) {
          <ul class="legenda" aria-label="Legenda wykresu" i18n-aria-label>
            @for (s of d.serie; track $index) {
              <li><span class="znak" [class]="'znak seria-' + $index"></span>{{ s.nazwa }}</li>
            }
          </ul>
        } @else {
          <p class="legenda">{{ d.serie[0]?.nazwa }}</p>
        }
        <div role="img" [attr.aria-label]="opis()">
          @if (poziomy()) {
            <div class="poziomy">
              @for (k of d.kategorie; track $index; let i = $index) {
                <div class="wiersz">
                  <span class="nazwa">{{ k }}</span>
                  @for (s of d.serie; track $index) {
                    <span class="tor">
                      <span
                        [class]="'slupek seria-' + $index"
                        [class.ujemny]="(s.wartosci[i] ?? 0) < 0"
                        [style.margin-inline-start.%]="0.7 * poczatek(s.wartosci[i])"
                        [style.width.%]="0.7 * rozmiar(s.wartosci[i])"
                      ></span>
                      <span class="wartosc">{{ s.opisy[i] }}</span>
                    </span>
                  }
                </div>
              }
            </div>
          } @else {
            <p class="odczyt">
              @if (wskazana() !== null) {
                <strong>{{ d.kategorie[wskazana()!] }}</strong>
                @for (s of d.serie; track $index) {
                  <span
                    ><span [class]="'znak seria-' + $index"></span>{{ s.nazwa }}:
                    {{ s.opisy[wskazana()!] || '—' }}</span
                  >
                }
              } @else {
                <span i18n>Wskaż słupek, aby zobaczyć wartości.</span>
              }
            </p>
            <div class="pionowy">
              @for (t of os(); track t) {
                <span class="linia" [class.zero]="t === 0" [style.bottom.%]="poczatek(0, t)"
                  ><span class="tyk">{{ skrot(t) }}</span></span
                >
              }
              <div class="kolumny" (pointerleave)="wskazana.set(null)">
                @for (k of d.kategorie; track $index; let i = $index) {
                  <div
                    class="kolumna"
                    [class.wskazana]="wskazana() === i"
                    [class.co-szeroko]="i % coIle(12) === 0"
                    [class.co-wasko]="i % coIle(4) === 0"
                    (pointerenter)="wskazana.set(i)"
                    (pointerdown)="wskazana.set(i)"
                  >
                    @for (s of d.serie; track $index) {
                      <span
                        [class]="'slupek seria-' + $index"
                        [class.ujemny]="(s.wartosci[i] ?? 0) < 0"
                        [style.bottom.%]="poczatek(s.wartosci[i])"
                        [style.height.%]="rozmiar(s.wartosci[i])"
                        [style.left]="polozenie($index)"
                      ></span>
                    }
                    <span class="etykieta">{{ k }}</span>
                  </div>
                }
              </div>
            </div>
          }
        </div>
        @if (d.pominieteKategorie > 0 || d.pominieteSerie > 0) {
          <figcaption i18n>Wykres pokazuje część danych. Komplet jest w tabeli.</figcaption>
        }
      </figure>
    }
  `,
  styles: `
    :host {
      display: block;
      container-type: inline-size;
    }
    figure {
      margin: 0 0 24px;
      color: var(--mat-sys-on-surface-variant);
      font: var(--mat-sys-body-small);
    }
    .legenda {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 16px;
      margin: 0 0 8px;
      padding: 0;
      list-style: none;
    }
    .znak {
      display: inline-block;
      width: 10px;
      height: 10px;
      margin-inline-end: 6px;
      border-radius: 3px;
    }
    .seria-0 {
      background: var(--mkp-wykres-1);
    }
    .seria-1 {
      background: var(--mkp-wykres-2);
    }
    .seria-2 {
      background: var(--mkp-wykres-3);
    }
    .odczyt {
      display: flex;
      flex-wrap: wrap;
      gap: 0 16px;
      min-height: 2.6em;
      margin: 0 0 8px;
      font-variant-numeric: tabular-nums;
    }
    .pionowy {
      position: relative;
      height: 220px;
      margin: 16px 8px 28px 56px;
    }
    .linia {
      position: absolute;
      inset-inline: 0;
      border-bottom: 1px solid var(--mkp-linia);
    }
    .linia.zero {
      border-color: var(--mat-sys-outline);
    }
    .tyk {
      position: absolute;
      right: 100%;
      bottom: -0.7em;
      padding-inline-end: 8px;
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }
    .kolumny {
      position: absolute;
      inset: 0;
      display: flex;
    }
    .kolumna {
      position: relative;
      flex: 1 1 0;
      min-width: 0;
      border-radius: 6px;
    }
    .kolumna.wskazana {
      background: var(--mkp-najazd);
    }
    .pionowy .slupek {
      position: absolute;
      width: min(calc(80% / var(--serie, 1) - 2px), 24px);
      transform: translateX(-50%);
      border-radius: 4px 4px 0 0;
    }
    .pionowy .slupek.ujemny {
      border-radius: 0 0 4px 4px;
    }
    .etykieta {
      position: absolute;
      top: calc(100% + 6px);
      left: 50%;
      display: none;
      transform: translateX(-50%);
      white-space: nowrap;
    }
    .co-szeroko .etykieta {
      display: block;
    }
    @container (max-width: 640px) {
      .etykieta,
      .co-szeroko .etykieta {
        display: none;
      }
      .co-wasko .etykieta {
        display: block;
      }
    }
    .poziomy {
      display: grid;
      gap: 10px;
    }
    .nazwa {
      display: block;
      overflow-wrap: anywhere;
    }
    .tor {
      display: flex;
      align-items: center;
      gap: 8px;
      min-height: 18px;
    }
    .poziomy .slupek {
      flex: none;
      height: 14px;
      border-radius: 0 4px 4px 0;
    }
    .poziomy .slupek.ujemny {
      border-radius: 4px 0 0 4px;
    }
    .wartosc {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }
    @media (forced-colors: active) {
      .slupek,
      .znak {
        border: 1px solid CanvasText;
      }
    }
  `,
  host: { '[style.--serie]': 'dane()?.serie?.length ?? 1' },
})
export class WykresRaportu {
  readonly wynik = input.required<WynikRaportu>();
  protected readonly wskazana = signal<number | null>(null);
  protected readonly dane = computed(() => daneWykresu(this.wynik()));
  protected readonly poziomy = computed(
    () => this.dane()?.kategorie.some((k) => k.length > 10) ?? false,
  );
  protected readonly os = computed(() => {
    const wartosci = this.dane()?.serie.flatMap((s) => s.wartosci) ?? [];
    return osWartosci(Math.min(0, ...wartosci), Math.max(0, ...wartosci));
  });
  private readonly zakres = computed(() => {
    const os = this.os();
    // Słupki poziome nie mają osi, więc wypełniają całą szerokość.
    const wartosci = this.dane()?.serie.flatMap((s) => s.wartosci) ?? [];
    return this.poziomy()
      ? { min: Math.min(0, ...wartosci), max: Math.max(0, ...wartosci) }
      : { min: os[0] ?? 0, max: os.at(-1) ?? 1 };
  });
  protected readonly opis = computed(() => {
    const d = this.dane();
    return d
      ? $localize`Wykres słupkowy: ${d.serie.map((s) => s.nazwa).join(', ')}:serie:, od „${d.kategorie[0]}:od:” do „${d.kategorie.at(-1)}:do:”. Dokładne wartości są w tabeli.`
      : '';
  });
  private readonly krotko = new Intl.NumberFormat('pl-PL', {
    notation: 'compact',
    maximumFractionDigits: 1,
  });

  /** Dolna krawędź słupka (albo linii osi) w procentach wysokości. */
  protected poczatek(wartosc = 0, linia = Math.min(0, wartosc)): number {
    const { min, max } = this.zakres();
    return ((linia - min) / (max - min || 1)) * 100;
  }

  protected rozmiar(wartosc = 0): number {
    const { min, max } = this.zakres();
    return (Math.abs(wartosc) / (max - min || 1)) * 100;
  }

  /** Środek słupka serii w obrębie kategorii: słupki obok siebie z odstępem 2 px. */
  protected polozenie(seria: number): string {
    const ile = this.dane()?.serie.length ?? 1;
    const przesuniecie = seria - (ile - 1) / 2;
    return `calc(50% + ${przesuniecie} * min(80% / ${ile}, 26px))`;
  }

  protected coIle(naj: number): number {
    return Math.ceil((this.dane()?.kategorie.length ?? 1) / naj);
  }

  protected skrot(wartosc: number): string {
    return this.krotko.format(wartosc);
  }
}

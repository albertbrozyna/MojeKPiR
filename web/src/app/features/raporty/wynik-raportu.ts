import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { WynikRaportu } from '../../core/raporty/raporty.service';
import { LICZBOWE, Sortowanie, formatujKomorke, widoczneWiersze } from './format-raportu';
import { WykresRaportu, daneWykresu } from './wykres-raportu';

/** Wynik raportu: wykres (gdy raport go podpowiada) i tabela z sortowaniem, filtrowaniem oraz sumami policzonymi przez serwer. */
@Component({
  selector: 'mkp-wynik-raportu',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, WykresRaportu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let w = wynik();
    @if (w.obcieto) {
      <p class="uwaga" role="status">
        @if (podglad()) {
          <ng-container i18n>Podgląd pokazuje tylko początek wyniku.</ng-container>
        } @else {
          <ng-container i18n
            >Wynik obcięty do limitu wierszy — zawęź parametry, aby zobaczyć komplet.</ng-container
          >
        }
      </p>
    }
    @if (maWykres()) {
      <button
        mat-stroked-button
        type="button"
        [attr.aria-expanded]="wykresWidoczny()"
        (click)="wykresWidoczny.set(!wykresWidoczny())"
      >
        @if (wykresWidoczny()) {
          <ng-container i18n>Ukryj wykres</ng-container>
        } @else {
          <ng-container i18n>Pokaż wykres</ng-container>
        }
      </button>
      @if (wykresWidoczny()) {
        <mkp-wykres-raportu [wynik]="w" />
      }
    }
    @if (w.wiersze.length > 1) {
      <div class="narzedzia">
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label i18n>Filtruj wynik</mat-label>
          <input
            matInput
            type="search"
            [value]="fraza()"
            (input)="fraza.set($any($event.target).value)"
          />
        </mat-form-field>
        <span role="status">
          @if (fraza().trim()) {
            <ng-container i18n
              >Wiersze: {{ wiersze().length }} z {{ w.wiersze.length }}. Sumy i eksport obejmują
              cały wynik.</ng-container
            >
          }
        </span>
      </div>
    }
    <div class="przewijana" role="region" tabindex="0" aria-label="Wynik raportu" i18n-aria-label>
      <table>
        <caption>
          {{
            w.nazwa
          }}
          ({{
            wiersze().length
          }})
        </caption>
        <thead>
          <tr>
            @for (k of w.kolumny; track k.klucz; let i = $index) {
              <th scope="col" [class.liczba]="liczbowa(k.typ)" [attr.aria-sort]="kierunek(i)">
                <button type="button" class="sortuj" (click)="sortuj(i)">
                  {{ k.etykieta }}
                  <span aria-hidden="true" class="strzalka">{{
                    sortowanie()?.kolumna === i ? (sortowanie()?.malejaco ? '▼' : '▲') : ''
                  }}</span>
                </button>
              </th>
            }
          </tr>
        </thead>
        <tbody>
          @for (wiersz of wiersze(); track wiersz) {
            <tr>
              @for (k of w.kolumny; track k.klucz; let i = $index) {
                @let tekst = formatuj(k, wiersz[i]);
                <td [class.liczba]="liczbowa(k.typ)" [class.krotka]="tekst.length <= 12">
                  {{ tekst }}
                </td>
              }
            </tr>
          } @empty {
            <tr>
              <td [attr.colspan]="w.kolumny.length">
                @if (w.wiersze.length > 0) {
                  <ng-container i18n>Żaden wiersz nie pasuje do filtra.</ng-container>
                } @else {
                  <ng-container i18n>Brak danych dla podanych parametrów.</ng-container>
                }
              </td>
            </tr>
          }
        </tbody>
        @if (sumy(); as s) {
          <tfoot>
            <tr>
              @for (k of w.kolumny; track k.klucz; let i = $index) {
                <td [class.liczba]="liczbowa(k.typ)">
                  @if (i === 0 && (s[0] === null || s[0] === undefined)) {
                    <ng-container i18n>Razem</ng-container>
                  } @else {
                    {{ formatuj(k, s[i]) }}
                  }
                </td>
              }
            </tr>
          </tfoot>
        }
      </table>
    </div>
  `,
  styles: `
    :host {
      display: block;
    }
    .uwaga {
      color: var(--mat-sys-tertiary);
    }
    mkp-wykres-raportu {
      margin-top: 16px;
    }
    .narzedzia {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px 16px;
      margin: 16px 0;
    }
    .narzedzia mat-form-field {
      width: min(100%, 320px);
    }
    .przewijana {
      max-height: 70vh;
      overflow: auto;
    }
    thead th {
      position: sticky;
      top: 0;
      z-index: 1;
      background: var(--mkp-karta);
    }
    .liczba {
      text-align: end;
      white-space: nowrap;
    }
    .krotka {
      white-space: nowrap;
    }
    .sortuj {
      min-height: 32px;
      padding: 0;
      border: 0;
      background: none;
      color: inherit;
      font: inherit;
      text-align: inherit;
      cursor: pointer;
    }
    tfoot td {
      position: sticky;
      bottom: 0;
      background: var(--mkp-karta);
      font-weight: 650;
      border-top: 2px solid var(--mat-sys-outline);
    }
  `,
})
export class WynikRaportuWidok {
  readonly wynik = input.required<WynikRaportu>();
  readonly podglad = input(false);
  protected readonly fraza = linkedSignal<WynikRaportu, string>({
    source: this.wynik,
    computation: () => '',
  });
  protected readonly sortowanie = linkedSignal<WynikRaportu, Sortowanie | null>({
    source: this.wynik,
    computation: () => null,
  });
  protected readonly wykresWidoczny = signal(true);
  protected readonly maWykres = computed(() => daneWykresu(this.wynik()) !== null);
  protected readonly wiersze = computed(() =>
    widoczneWiersze(this.wynik().kolumny, this.wynik().wiersze, this.fraza(), this.sortowanie()),
  );
  protected readonly sumy = computed(() => {
    const s = this.wynik().podsumowanie;
    return s?.some((x) => x !== null) && this.wynik().wiersze.length > 0 ? s : null;
  });
  protected readonly formatuj = formatujKomorke;

  protected liczbowa = (typ: string) => LICZBOWE.includes(typ);

  protected kierunek(i: number): 'ascending' | 'descending' | null {
    const s = this.sortowanie();
    return s?.kolumna === i ? (s.malejaco ? 'descending' : 'ascending') : null;
  }

  /** Rosnąco → malejąco → kolejność raportu. */
  protected sortuj(kolumna: number): void {
    this.sortowanie.update((s) =>
      s?.kolumna !== kolumna
        ? { kolumna, malejaco: false }
        : s.malejaco
          ? null
          : { kolumna, malejaco: true },
    );
  }
}

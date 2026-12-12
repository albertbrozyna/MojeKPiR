import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { problemZBledu } from '../../core/auth/problem';
import {
  Komorka,
  KolumnaRaportu,
  OpisRaportu,
  ParametrRaportu,
  RaportyService,
  WartosciParametrow,
  WynikRaportu,
} from '../../core/raporty/raporty.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

/** Zamienia wartości formularza na tekstowe parametry API (puste pominięte); typowanie i walidację robi serwer. */
export function parametryDoApi(
  definicje: ParametrRaportu[],
  wartosci: Record<string, unknown>,
): WartosciParametrow {
  const wynik: WartosciParametrow = {};
  for (const d of definicje) {
    const v = wartosci[d.nazwa];
    if (d.typ === 'bool') {
      wynik[d.nazwa] = v ? 'true' : 'false';
    } else if (v !== null && v !== undefined && String(v).trim() !== '') {
      wynik[d.nazwa] = String(v).trim();
    }
  }
  return wynik;
}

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
        ? wartosc.toLocaleString('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
        : String(wartosc);
    case 'number':
    case 'whole':
      return typeof wartosc === 'number' ? wartosc.toLocaleString('pl-PL') : String(wartosc);
    case 'bool':
      return wartosc ? 'Tak' : 'Nie';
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

/**
 * Ekran raportów (ADR-050): katalog z serwera, formularz parametrów budowany z metadanych, tabela wyniku
 * i eksport (przyciski tylko dla formatów zwróconych przez serwer, czyli przy uprawnieniu eksportu).
 */
@Component({
  selector: 'mkp-raporty',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Raporty</h1></mat-card-header>
      <mat-card-content>
        @if (raporty().length === 0 && !blad()) {
          <p i18n>Brak dostępnych raportów.</p>
        }
        <ul class="katalog">
          @for (r of raporty(); track r.kod) {
            <li>
              <button
                mat-button
                type="button"
                [attr.aria-pressed]="r.kod === wybrany()?.kod"
                (click)="wybierz(r)"
              >
                {{ r.nazwa }}
              </button>
              <span class="opis">{{ r.opis }}</span>
            </li>
          }
        </ul>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    @if (wybrany(); as r) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title>{{ r.nazwa }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="uruchom()" novalidate>
            @for (p of r.parametry; track p.nazwa) {
              @switch (p.typ) {
                @case ('bool') {
                  <mat-checkbox [formControlName]="p.nazwa">{{ p.etykieta }}</mat-checkbox>
                }
                @case ('choice') {
                  <mat-form-field appearance="outline">
                    <mat-label>{{ p.etykieta }}</mat-label>
                    <mat-select [formControlName]="p.nazwa">
                      @if (!p.wymagany) {
                        <mat-option value="" i18n>(dowolny)</mat-option>
                      }
                      @for (o of p.opcje ?? []; track o.value) {
                        <mat-option [value]="o.value">{{ o.label }}</mat-option>
                      }
                    </mat-select>
                  </mat-form-field>
                }
                @default {
                  <mat-form-field appearance="outline">
                    <mat-label>{{ p.etykieta }}</mat-label>
                    <input
                      matInput
                      [formControlName]="p.nazwa"
                      [type]="p.typ === 'number' ? 'number' : p.typ === 'date' ? 'date' : 'text'"
                      [attr.maxlength]="p.maksDlugosc"
                      [attr.min]="p.min"
                      [attr.max]="p.max"
                      [required]="p.wymagany"
                    />
                  </mat-form-field>
                }
              }
            }
            @for (b of bledyPol(); track b.pole) {
              <p class="blad" role="alert">{{ b.pole }}: {{ b.tekst }}</p>
            }
            <div class="przyciski">
              <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Uruchom</button>
              @if (wynik()) {
                @for (f of formaty(); track f) {
                  <button
                    mat-stroked-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="eksportuj(f)"
                  >
                    <ng-container i18n>Eksport</ng-container> {{ f.toUpperCase() }}
                  </button>
                }
              }
            </div>
          </form>
        </mat-card-content>
      </mat-card>
    }

    @if (wynik(); as w) {
      <mat-card appearance="outlined">
        <mat-card-content>
          @if (w.obcieto) {
            <p class="uwaga" role="status" i18n>
              Wynik obcięty do limitu wierszy — zawęź parametry, aby zobaczyć komplet.
            </p>
          }
          <div class="tabela" tabindex="0" role="region" [attr.aria-label]="w.nazwa">
            <div
              class="przewijana"
              role="region"
              tabindex="0"
              aria-label="Wynik raportu"
              i18n-aria-label
            >
              <table>
                <caption>
                  {{
                    w.nazwa
                  }}
                  ({{
                    w.wiersze.length
                  }})
                </caption>
                <thead>
                  <tr>
                    @for (k of w.kolumny; track k.klucz) {
                      <th scope="col" [class]="'typ-' + k.typ">{{ k.etykieta }}</th>
                    }
                  </tr>
                </thead>
                <tbody>
                  @for (wiersz of w.wiersze; track $index) {
                    <tr>
                      @for (k of w.kolumny; track k.klucz; let i = $index) {
                        <td [class]="'typ-' + k.typ">{{ formatuj(k, wiersz[i]) }}</td>
                      }
                    </tr>
                  } @empty {
                    <tr>
                      <td [attr.colspan]="w.kolumny.length" i18n>
                        Brak danych dla podanych parametrów.
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </mat-card-content>
      </mat-card>
    }
  `,
  styles:
    FORMULARZ_STYLE +
    `
    :host { display: flex; flex-direction: column; gap: 16px; }
    .katalog { list-style: none; padding: 0; margin: 0; }
    .opis { opacity: 0.7; margin-left: 8px; }
    .przyciski { display: flex; gap: 8px; flex-wrap: wrap; }
    .tabela { overflow: auto; max-height: 60vh; }
    table { border-collapse: collapse; width: 100%; }
    th, td { padding: 4px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    th.typ-money, td.typ-money, th.typ-number, td.typ-number, th.typ-whole, td.typ-whole { text-align: right; }
    .uwaga { color: var(--mat-sys-tertiary); }
  `,
})
export class Raporty implements OnInit {
  private readonly api = inject(RaportyService);
  protected readonly raporty = signal<OpisRaportu[]>([]);
  protected readonly formaty = signal<string[]>([]);
  protected readonly wybrany = signal<OpisRaportu | null>(null);
  protected readonly wynik = signal<WynikRaportu | null>(null);
  protected readonly blad = signal('');
  protected readonly bledy = signal<Record<string, string>>({});
  protected readonly trwa = signal(false);
  protected readonly bledyPol = computed(() =>
    Object.entries(this.bledy()).map(([pole, tekst]) => ({ pole, tekst })),
  );
  protected form = new FormGroup<Record<string, FormControl>>({});
  protected readonly formatuj = formatujKomorke;

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const katalog = await this.api.katalog();
      this.raporty.set(katalog.raporty);
      this.formaty.set(katalog.formatyEksportu);
    });
  }

  protected wybierz(r: OpisRaportu): void {
    this.wybrany.set(r);
    this.wynik.set(null);
    this.bledy.set({});
    this.blad.set('');
    this.form = new FormGroup<Record<string, FormControl>>(
      Object.fromEntries(
        r.parametry.map((p) => [
          p.nazwa,
          new FormControl(p.typ === 'bool' ? p.domyslna === 'true' : (p.domyslna ?? ''), {
            nonNullable: true,
          }),
        ]),
      ),
    );
  }

  protected async uruchom(): Promise<void> {
    const r = this.wybrany();
    if (!r) {
      return;
    }
    await this.wykonaj(async () =>
      this.wynik.set(await this.api.wykonaj(r.kod, this.parametry(r))),
    );
  }

  protected async eksportuj(format: string): Promise<void> {
    const r = this.wybrany();
    if (!r) {
      return;
    }
    await this.wykonaj(async () => {
      const plik = await this.api.eksportuj(r.kod, format, this.parametry(r));
      this.zapiszPlik(plik.blob, plik.nazwa);
    });
  }

  /** Pobranie pliku przez tymczasowy odnośnik (wydzielone, by testy mogły je podmienić). */
  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
  }

  private parametry(r: OpisRaportu): WartosciParametrow {
    return parametryDoApi(r.parametry, this.form.getRawValue());
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    this.bledy.set({});
    this.trwa.set(true);
    try {
      await akcja();
    } catch (err) {
      const problem = problemZBledu(err);
      const pola: Record<string, string> = {};
      for (const [klucz, komunikaty] of Object.entries(problem.errors ?? {})) {
        pola[klucz.replace(/^parametry\./, '')] = komunikaty.join(' ');
      }
      this.bledy.set(pola);
      this.blad.set(
        problem.status === 403
          ? 'Brak uprawnień do tej operacji.'
          : (problem.detail ?? problem.title ?? 'Operacja nie powiodła się.'),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}

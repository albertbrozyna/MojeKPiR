import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  OnInit,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { problemZBledu } from '../../core/auth/problem';
import { OstatnieParametry } from '../../core/raporty/ostatnie-parametry.service';
import {
  OpisRaportu,
  ParametrRaportu,
  RaportyService,
  WartosciParametrow,
  WynikRaportu,
} from '../../core/raporty/raporty.service';
import { FORMULARZ_STYLE } from '../../shared/formularz.styles';
import { WynikRaportuWidok } from './wynik-raportu';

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
    RouterLink,
    WynikRaportuWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Raporty</h1></mat-card-header>
      <mat-card-content>
        @if (raporty().length === 0 && !blad()) {
          <p i18n>Brak dostępnych raportów.</p>
        }
        <div class="przyciski">
          @if (raporty().length > 8) {
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label i18n>Szukaj raportu</mat-label>
              <input
                matInput
                type="search"
                [value]="szukane()"
                (input)="szukane.set($any($event.target).value)"
              />
            </mat-form-field>
          }
          @if (moznaTworzyc()) {
            <a mat-stroked-button routerLink="/raporty/nowy" i18n>Nowy raport</a>
          }
        </div>
        @for (g of grupy(); track g.nazwa) {
          @if (grupy().length > 1) {
            <h2>{{ g.nazwa }}</h2>
          }
          <ul class="katalog">
            @for (r of g.raporty; track r.kod) {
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
        }
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    @if (wybrany(); as r) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title #naglowek tabindex="-1">{{ r.nazwa }}</h2>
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
              @if (r.parametry.length > 0) {
                <button mat-button type="button" [disabled]="trwa()" (click)="domyslne()" i18n>
                  Przywróć domyślne
                </button>
              }
              @if (r.wlasny) {
                <a mat-button [routerLink]="['/raporty', idWlasnego(r), 'edycja']" i18n
                  >Edytuj raport</a
                >
              }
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
          <mkp-wynik-raportu [wynik]="w" />
        </mat-card-content>
      </mat-card>
    }
  `,
  styles:
    FORMULARZ_STYLE +
    `
    :host { display: flex; flex-direction: column; gap: 16px; }
    h2 { scroll-margin-top: 80px; }
    .katalog { list-style: none; padding: 0; margin: 0; }
    .katalog li { padding: 4px 0; }
    .opis { display: block; padding-inline-start: 12px; color: var(--mat-sys-on-surface-variant); }
    .przyciski { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
  `,
})
export class Raporty implements OnInit {
  private readonly api = inject(RaportyService);
  private readonly ostatnie = inject(OstatnieParametry);
  private readonly injector = inject(Injector);
  private readonly naglowek = viewChild<ElementRef<HTMLElement>>('naglowek');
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
  protected readonly moznaTworzyc = signal(false);
  protected readonly szukane = signal('');
  protected readonly grupy = computed(() => {
    const fraza = this.szukane().trim().toLocaleLowerCase('pl');
    const pasujace = this.raporty().filter((r) =>
      `${r.nazwa} ${r.opis}`.toLocaleLowerCase('pl').includes(fraza),
    );
    return [
      { nazwa: $localize`Moje i firmowe`, raporty: pasujace.filter((r) => r.wlasny) },
      { nazwa: $localize`Wbudowane`, raporty: pasujace.filter((r) => !r.wlasny) },
    ].filter((g) => g.raporty.length > 0);
  });

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const katalog = await this.api.katalog();
      this.raporty.set(katalog.raporty);
      this.formaty.set(katalog.formatyEksportu);
      this.moznaTworzyc.set(katalog.moznaTworzyc ?? false);
    });
  }

  protected wybierz(r: OpisRaportu): void {
    this.wybrany.set(r);
    this.wynik.set(null);
    this.bledy.set({});
    this.blad.set('');
    this.form = this.formularz(r, this.ostatnie.odczytaj(r));
    // Przy długiej liście parametry są poza ekranem (zwłaszcza na telefonie).
    afterNextRender(() => this.naglowek()?.nativeElement.focus(), { injector: this.injector });
  }

  protected domyslne(): void {
    const r = this.wybrany();
    if (r) {
      this.ostatnie.zapomnij(r);
      this.form = this.formularz(r, {});
    }
  }

  protected idWlasnego = (r: OpisRaportu) => r.kod.replace('wlasny.', '');

  private formularz(r: OpisRaportu, zapamietane: WartosciParametrow) {
    return new FormGroup<Record<string, FormControl>>(
      Object.fromEntries(
        r.parametry.map((p) => {
          const wartosc = zapamietane[p.nazwa] ?? p.domyslna ?? '';
          return [
            p.nazwa,
            new FormControl(p.typ === 'bool' ? wartosc === 'true' : wartosc, { nonNullable: true }),
          ];
        }),
      ),
    );
  }

  protected async uruchom(): Promise<void> {
    const r = this.wybrany();
    if (!r) {
      return;
    }
    await this.wykonaj(async () => {
      const parametry = this.parametry(r);
      this.wynik.set(await this.api.wykonaj(r.kod, parametry));
      this.ostatnie.zapisz(r, parametry);
    });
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
          ? $localize`Brak uprawnień do tej operacji.`
          : (problem.detail ?? problem.title ?? $localize`Operacja nie powiodła się.`),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}

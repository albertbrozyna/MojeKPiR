import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  output,
  signal,
} from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  BladZSerwera,
  czyMoneyZlozone,
  czyWidoczne,
  czyWymagane,
  splaszcz,
  walidatorPola,
  zbudujPayload,
} from '../../core/ui-engine/engine';
import { MetadanePola } from '../../core/ui-engine/models';
import {
  UkladModel,
  UkladPole,
  UkladZakladka,
  sekcjeWidoku,
  stylPola,
} from '../../core/uklady/uklad-model';
import { PoleLookup } from './pola/pole-lookup';
import { PoleSlownik } from './pola/pole-slownik';
import { PoleMoney } from './pola/pole-money';
import { PolePlik } from './pola/pole-plik';

interface PoleWSekcji {
  p: MetadanePola;
  u: UkladPole | null;
}

interface Sekcja {
  id: string;
  nazwa: string;
  kolumny: number;
  zakladka: string | null;
  pola: PoleWSekcji[];
}

/**
 * Formularz budowany z metadanych backendu (ADR-044). Nie zawiera reguł domenowych: widoczność/wymagalność/limity
 * pochodzą z `FieldMetadata`, a walidacja klienta jest wyłącznie UX — błędy serwera są mapowane na pola.
 */
@Component({
  selector: 'mkp-dynamic-form',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    NgTemplateOutlet,
    PoleLookup,
    PoleSlownik,
    PoleMoney,
    PolePlik,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form()" (ngSubmit)="wyslij()" novalidate>
      @if (zakladki().length > 0) {
        <div class="zakladki" role="tablist" aria-label="Zakładki formularza">
          @for (z of zakladki(); track z.id) {
            <button
              type="button"
              role="tab"
              class="zakladka"
              [id]="'zak-' + z.id"
              [attr.aria-selected]="aktywna() === z.id"
              [attr.tabindex]="aktywna() === z.id ? 0 : -1"
              (click)="aktywnaZakladka.set(z.id)"
              (keydown)="klawiszeZakladek($event)"
            >
              {{ z.etykieta }}
            </button>
          }
        </div>
      }
      @for (s of sekcje(); track s.id) {
        <fieldset
          class="sekcja"
          [attr.role]="s.zakladka ? 'tabpanel' : null"
          [attr.aria-labelledby]="s.zakladka ? 'zak-' + s.zakladka : null"
        >
          @if (s.nazwa) {
            <legend>{{ s.nazwa }}</legend>
          }
          <div
            class="siatka"
            [style.grid-template-columns]="'repeat(' + s.kolumny + ', minmax(0, 1fr))'"
          >
            @for (w of s.pola; track w.p.name) {
              <div
                class="komorka"
                [style]="stylKomorki(w, s.kolumny)"
                [style.text-align]="w.u?.wyrownanie ?? null"
                [attr.data-polozenie]="w.u?.polozenie ?? null"
              >
                <ng-container
                  [ngTemplateOutlet]="poleTpl"
                  [ngTemplateOutletContext]="{ $implicit: w.p }"
                />
                @if (w.u?.podpowiedz; as pomoc) {
                  <small class="pomoc">{{ pomoc }}</small>
                }
              </div>
            }
          </div>
        </fieldset>
      }
      <ng-template #poleTpl let-p>
        @switch (p.type) {
          @case ('boolean') {
            <mat-checkbox [formControlName]="p.name">{{ p.label }}</mat-checkbox>
          }
          @case ('multienum') {
            <mat-form-field appearance="outline">
              <mat-label>{{ p.label }}</mat-label>
              <mat-select [formControlName]="p.name" [required]="wymagane(p)" multiple>
                @for (o of p.options ?? []; track o.value) {
                  <mat-option [value]="o.value">{{ o.label }}</mat-option>
                }
              </mat-select>
              <mat-error>{{ blad(p) }}</mat-error>
            </mat-form-field>
          }
          @case ('lookup') {
            <mkp-pole-lookup
              [formControlName]="p.name"
              [etykieta]="p.label"
              [zrodlo]="p.lookupSource"
              [wymagane]="wymagane(p)"
              [blad]="blad(p)"
            />
          }
          @case ('slownik') {
            <mkp-pole-slownik
              [formControlName]="p.name"
              [etykieta]="p.label"
              [zrodlo]="p.lookupSource"
              [wymagane]="wymagane(p)"
              [blad]="blad(p)"
            />
          }
          @case ('file') {
            <mkp-pole-plik
              [formControlName]="p.name"
              [etykieta]="p.label"
              [wymagane]="wymagane(p)"
              [blad]="blad(p)"
            />
          }
          @case ('money') {
            @if (moneyZlozone(p)) {
              <mkp-pole-money
                [formControlName]="p.name"
                [etykieta]="p.label"
                [waluty]="p.options"
                [wymagane]="wymagane(p)"
                [blad]="blad(p)"
              />
            } @else {
              <mat-form-field appearance="outline">
                <mat-label>{{ p.label }}</mat-label>
                <input
                  matInput
                  inputmode="decimal"
                  [formControlName]="p.name"
                  [required]="wymagane(p)"
                  [attr.maxlength]="p.maxLength"
                />
                <mat-error>{{ blad(p) }}</mat-error>
              </mat-form-field>
            }
          }
          @case ('enum') {
            <mat-form-field appearance="outline">
              <mat-label>{{ p.label }}</mat-label>
              <mat-select [formControlName]="p.name" [required]="wymagane(p)">
                @if (!wymagane(p)) {
                  <mat-option value="">—</mat-option>
                }
                @for (o of p.options ?? []; track o.value) {
                  <mat-option [value]="o.value">{{ o.label }}</mat-option>
                }
              </mat-select>
              <mat-error>{{ blad(p) }}</mat-error>
            </mat-form-field>
          }
          @case ('textarea') {
            <mat-form-field appearance="outline">
              <mat-label>{{ p.label }}</mat-label>
              <textarea
                matInput
                rows="3"
                [formControlName]="p.name"
                [required]="wymagane(p)"
              ></textarea>
              <mat-error>{{ blad(p) }}</mat-error>
            </mat-form-field>
          }
          @default {
            <mat-form-field appearance="outline">
              <mat-label>{{ p.label }}</mat-label>
              <input
                matInput
                [type]="typWejscia(p)"
                [attr.autocomplete]="p.type === 'password' ? 'off' : null"
                [attr.inputmode]="
                  p.type === 'decimal' ? 'decimal' : p.type === 'integer' ? 'numeric' : null
                "
                [formControlName]="p.name"
                [required]="wymagane(p)"
                [attr.maxlength]="p.maxLength"
              />
              <mat-error>{{ blad(p) }}</mat-error>
            </mat-form-field>
          }
        }
      </ng-template>
      @for (b of bledyOgolne(); track b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      @if (bledySerwera()?.komunikat; as k) {
        <p class="blad" role="alert">
          {{ k }}
          @if (bledySerwera()?.traceId; as t) {
            <small>(ślad: {{ t }})</small>
          }
        </p>
      }
      <div class="akcje">
        @if (!tylkoPola()) {
          <button mat-flat-button type="submit" [disabled]="trwa() || !edytowalne()">
            {{ etykieta() }}
          </button>
        }
        <ng-content />
      </div>
    </form>
  `,
  styles: `
    form {
      display: flex;
      flex-direction: column;
      gap: 8px;
      max-width: 960px;
      container-type: inline-size;
    }
    fieldset {
      border: 0;
      padding: 0;
      margin: 0 0 8px;
      min-width: 0;
    }
    mat-form-field {
      width: 100%;
      /* Długie etykiety (np. z metadanych serwera) nie mogą poszerzać strony na wąskich ekranach. */
      overflow-x: clip;
    }
    .siatka {
      display: grid;
      gap: 0 16px;
    }
    .komorka {
      display: flex;
      flex-direction: column;
      min-width: 0;
    }
    .pomoc {
      color: var(--mat-sys-on-surface-variant);
      margin-bottom: 8px;
    }
    .zakladki {
      display: flex;
      gap: 4px;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    .zakladka {
      background: none;
      border: 0;
      padding: 8px 16px;
      cursor: pointer;
      font: var(--mat-sys-label-large);
      color: inherit;
    }
    .zakladka[aria-selected='true'] {
      border-bottom: 2px solid var(--mat-sys-primary);
      color: var(--mat-sys-primary);
    }
    /* Responsywność: na wąskim ekranie układ degraduje się do jednej kolumny (ADR-062). */
    @container (max-width: 600px) {
      .siatka {
        grid-template-columns: minmax(0, 1fr) !important;
      }
      .komorka {
        grid-column: 1 / -1 !important;
        grid-row: auto !important;
      }
    }
    legend {
      font: var(--mat-sys-title-medium);
      font-weight: 650;
      padding: 0;
      margin-bottom: 12px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .akcje {
      display: flex;
      gap: 8px;
    }
  `,
})
export class DynamicForm {
  readonly pola = input.required<MetadanePola[]>();
  readonly wartosci = input<unknown>(null);
  readonly bledySerwera = input<BladZSerwera | null>(null);
  readonly etykieta = input('Zapisz');
  /** Układ interfejsu (ADR-062): sekcje/zakładki/siatka; `null` = układ domyślny z `section` metadanych. */
  readonly uklad = input<UkladModel | null>(null);
  readonly trwa = input(false);
  /**
   * Tryb części większego formularza (np. powtarzalna pozycja dokumentu): bez własnego przycisku zapisu — rodzic zbiera
   * wartości wszystkich części przez `zbierz()` i wysyła je jednym żądaniem.
   */
  readonly tylkoPola = input(false);
  readonly zapisz = output<Record<string, unknown>>();

  protected readonly form = computed(() => {
    const grupa = new FormGroup<Record<string, FormControl>>({});
    const poczatkowe = splaszcz(this.wartosci(), this.pola());
    const biezace = () => grupa.getRawValue() as Record<string, unknown>;
    for (const p of this.pola()) {
      grupa.addControl(
        p.name,
        new FormControl(
          { value: poczatkowe[p.name], disabled: !p.editable },
          { validators: walidatorPola(p, biezace), nonNullable: true },
        ),
      );
    }
    return grupa;
  });

  /** Wstawia podpowiedziane wartości; pozostałe wpisane pola zostają bez zmian. */
  uzupelnij(wartosci: Record<string, unknown>): void {
    this.form().patchValue(wartosci);
    this.form().markAsDirty();
  }

  /** Licznik zmian wartości formularza — wyzwala przeliczenie widoczności i walidacji (zależnych od innych pól). */
  private readonly zmiany = signal(0);

  protected readonly aktywnaZakladka = signal<string | null>(null);
  protected readonly aktywna = computed(
    () => this.aktywnaZakladka() ?? this.zakladki()[0]?.id ?? null,
  );

  protected readonly zakladki = computed<UkladZakladka[]>(() =>
    [...(this.uklad()?.zakladki ?? [])].sort((a, b) => a.kolejnosc - b.kolejnosc),
  );

  protected readonly sekcje = computed<Sekcja[]>(() => {
    this.zmiany();
    const wartosci = this.form().getRawValue() as Record<string, unknown>;
    const widoczne = this.pola().filter((x) => czyWidoczne(x, wartosci));
    const uklad = this.uklad();
    if (uklad === null) {
      const sekcje = new Map<string, PoleWSekcji[]>();
      for (const p of widoczne) {
        const nazwa = p.section ?? '';
        sekcje.set(nazwa, [...(sekcje.get(nazwa) ?? []), { p, u: null }]);
      }
      return [...sekcje].map(([nazwa, pola]) => ({
        id: nazwa,
        nazwa,
        kolumny: 2,
        zakladka: null,
        pola,
      }));
    }
    const wgNazwy = new Map(widoczne.map((p) => [p.name, p]));
    const zakladka = this.aktywnaZakladka() ?? this.zakladki()[0]?.id ?? null;
    const wynik: Sekcja[] = [];
    for (const w of sekcjeWidoku(uklad, true)) {
      if (w.sekcja.zakladka !== null && w.sekcja.zakladka !== zakladka) {
        continue;
      }
      const pola = w.pola.flatMap((u) => {
        const p = wgNazwy.get(u.klucz);
        return p ? [{ p, u }] : [];
      });
      if (pola.length > 0) {
        wynik.push({
          id: w.sekcja.id,
          nazwa: w.sekcja.etykieta ?? '',
          kolumny: w.sekcja.kolumny,
          zakladka: w.sekcja.zakladka,
          pola,
        });
      }
    }
    // Pola spoza układu (np. dodane po jego zapisaniu) nie znikają: trafiają do sekcji awaryjnej.
    const wUkladzie = new Set(uklad.pola.map((u) => u.klucz));
    const luzne = widoczne.filter((p) => !wUkladzie.has(p.name)).map((p) => ({ p, u: null }));
    if (luzne.length > 0) {
      wynik.push({ id: '__pozostale', nazwa: '', kolumny: 1, zakladka: null, pola: luzne });
    }
    return wynik;
  });

  protected readonly edytowalne = computed(() => this.pola().some((p) => p.editable));
  protected readonly bledyOgolne = computed(() => this.bledySerwera()?.bledyOgolne ?? []);

  constructor() {
    // Po zmianie wartości przelicz walidację (requiredWhen/visibleWhen zależą od innych pól).
    effect((onCleanup) => {
      const sub = this.form().valueChanges.subscribe(() => this.zmiany.update((n) => n + 1));
      onCleanup(() => sub.unsubscribe());
    });
    effect(() => {
      this.zmiany();
      for (const c of Object.values(this.form().controls)) {
        c.updateValueAndValidity({ emitEvent: false });
      }
    });
    effect(() => {
      const bledy = this.bledySerwera()?.bledyPol ?? {};
      for (const [nazwa, komunikaty] of Object.entries(bledy)) {
        this.form().controls[nazwa]?.setErrors({ serwer: komunikaty.join(' ') });
        this.form().controls[nazwa]?.markAsTouched();
      }
    });
  }

  protected stylKomorki(w: PoleWSekcji, kolumny: number): Record<string, string> {
    // Bez zapisanego układu: dwie kolumny, długi tekst na całą szerokość.
    if (w.u === null && w.p.type !== 'textarea') {
      return {};
    }
    return stylPola(
      {
        kolumna: w.u?.kolumna ?? null,
        wiersz: w.u?.wiersz ?? null,
        szerokosc: w.u?.szerokosc ?? null,
      },
      Math.max(kolumny, 1),
    );
  }

  /** Nawigacja strzałkami po zakładkach (wzorzec WAI-ARIA tabs). */
  protected klawiszeZakladek(e: KeyboardEvent): void {
    const lista = this.zakladki();
    const i = lista.findIndex((z) => z.id === (this.aktywnaZakladka() ?? lista[0]?.id));
    const krok = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (krok === 0 || lista.length === 0) {
      return;
    }
    e.preventDefault();
    const cel = lista[(i + krok + lista.length) % lista.length];
    if (cel) {
      this.aktywnaZakladka.set(cel.id);
      (e.currentTarget as HTMLElement).parentElement
        ?.querySelector<HTMLElement>(`#zak-${cel.id}`)
        ?.focus();
    }
  }

  protected moneyZlozone(p: MetadanePola): boolean {
    return czyMoneyZlozone(p);
  }

  protected typWejscia(p: MetadanePola): string {
    switch (p.type) {
      case 'date':
        return 'date';
      case 'email':
        return 'email';
      case 'url':
        return 'url';
      case 'password':
        return 'password';
      default:
        return 'text';
    }
  }

  protected wymagane(p: MetadanePola): boolean {
    return czyWymagane(p, this.form().getRawValue() as Record<string, unknown>);
  }

  protected blad(p: MetadanePola): string {
    const e = this.form().controls[p.name]?.errors;
    if (!e) {
      return '';
    }
    if (e['serwer']) {
      return String(e['serwer']);
    }
    if (e['required']) {
      return 'Pole wymagane.';
    }
    if (e['maxlength']) {
      return `Najwyżej ${p.maxLength} znaków.`;
    }
    if (e['minlength']) {
      return `Co najmniej ${p.minLength} znaków.`;
    }
    if (e['pattern']) {
      return 'Niepoprawny format.';
    }
    if (e['integer']) {
      return 'Wpisz liczbę całkowitą.';
    }
    if (e['email']) {
      return 'Niepoprawny adres e-mail.';
    }
    if (e['url']) {
      return 'Niepoprawny adres URL (http/https).';
    }
    if (e['waluta']) {
      return 'Podaj trzyliterowy kod waluty.';
    }
    if (e['number'] || e['min'] || e['max']) {
      return 'Niepoprawna liczba lub poza zakresem.';
    }
    return e['nip'] ? 'Niepoprawny NIP (suma kontrolna).' : 'Niepoprawna wartość.';
  }

  /** Waliduje formularz (oznacza pola jako dotknięte) i zwraca payload albo `null`, gdy są błędy. */
  zbierz(): Record<string, unknown> | null {
    this.form().markAllAsTouched();
    if (this.form().invalid) {
      return null;
    }
    return zbudujPayload(this.pola(), this.form().getRawValue() as Record<string, unknown>);
  }

  /** Bieżące wartości bez walidacji — dla podpowiedzi zależnych od niedokończonego formularza. */
  odczytaj(): Record<string, unknown> {
    return zbudujPayload(this.pola(), this.form().getRawValue() as Record<string, unknown>);
  }

  protected wyslij(): void {
    const payload = this.zbierz();
    if (payload !== null) {
      this.zapisz.emit(payload);
    }
  }
}

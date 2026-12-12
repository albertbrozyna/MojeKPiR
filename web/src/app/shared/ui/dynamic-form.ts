import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  output,
  signal,
} from '@angular/core';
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
import { PoleLookup } from './pola/pole-lookup';
import { PoleMoney } from './pola/pole-money';

interface Sekcja {
  nazwa: string;
  pola: MetadanePola[];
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
    PoleLookup,
    PoleMoney,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form()" (ngSubmit)="wyslij()" novalidate>
      @for (s of sekcje(); track s.nazwa) {
        <fieldset>
          <legend>{{ s.nazwa }}</legend>
          @for (p of s.pola; track p.name) {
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
          }
        </fieldset>
      }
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
        <button mat-flat-button type="submit" [disabled]="trwa() || !edytowalne()">
          {{ etykieta() }}
        </button>
        <ng-content />
      </div>
    </form>
  `,
  styles: `
    form,
    fieldset {
      display: flex;
      flex-direction: column;
      gap: 8px;
      max-width: 480px;
    }
    fieldset {
      border: 0;
      padding: 0;
      margin: 0 0 8px;
      min-width: 0;
    }
    mat-form-field {
      width: 100%;
    }
    legend {
      font: var(--mat-sys-title-medium);
      margin-bottom: 8px;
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
  readonly trwa = input(false);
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

  /** Licznik zmian wartości formularza — wyzwala przeliczenie widoczności i walidacji (zależnych od innych pól). */
  private readonly zmiany = signal(0);

  protected readonly sekcje = computed<Sekcja[]>(() => {
    this.zmiany();
    const wartosci = this.form().getRawValue() as Record<string, unknown>;
    const sekcje = new Map<string, MetadanePola[]>();
    for (const p of this.pola().filter((x) => czyWidoczne(x, wartosci))) {
      const nazwa = p.section ?? '';
      sekcje.set(nazwa, [...(sekcje.get(nazwa) ?? []), p]);
    }
    return [...sekcje].map(([nazwa, pola]) => ({ nazwa, pola }));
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

  protected wyslij(): void {
    this.form().markAllAsTouched();
    if (this.form().invalid) {
      return;
    }
    this.zapisz.emit(
      zbudujPayload(this.pola(), this.form().getRawValue() as Record<string, unknown>),
    );
  }
}

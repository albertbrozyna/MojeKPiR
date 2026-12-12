import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { BladZSerwera } from '../../../core/ui-engine/engine';
import { OpcjeEdytor } from './opcje-edytor';
import { DeskryptorOpcji, StanOpcji, deskryptory, opcjeZeStanu, stanZOpcji } from './opcje-schema';
import { Definicja, KatalogTypow, TYPY_Z_DOMYSLNA, WZORZEC_KLUCZA } from './modele';

export interface ZapisDefinicji {
  /** Treść żądania POST (nowa) lub PUT (zmiana). */
  dane: Record<string, unknown>;
}

/** Formularz definicji pola własnego: klucz/typ/wrażliwość są niezmienne po utworzeniu (ADR-046), opcje wynikają ze schematu typu. */
@Component({
  selector: 'mkp-definicja-formularz',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    OpcjeEdytor,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form" (ngSubmit)="wyslij()" novalidate [attr.aria-label]="naglowek()">
      <h2>{{ naglowek() }}</h2>
      <mat-form-field appearance="outline">
        <mat-label i18n>Klucz</mat-label>
        <input matInput formControlName="klucz" maxlength="40" required />
        <mat-hint i18n>Małe litery, cyfry i _ ; niezmienny po utworzeniu</mat-hint>
        <mat-error>{{
          blad('klucz', 'Klucz: małe litery, cyfry i _, zaczyna się od litery.')
        }}</mat-error>
      </mat-form-field>
      <mat-form-field appearance="outline">
        <mat-label i18n>Etykieta</mat-label>
        <input matInput formControlName="etykieta" maxlength="100" required />
        <mat-error>{{ blad('etykieta', 'Podaj etykietę.') }}</mat-error>
      </mat-form-field>
      <mat-form-field appearance="outline">
        <mat-label i18n>Typ pola</mat-label>
        <mat-select formControlName="typ" required>
          @for (t of katalog().typy; track t.klucz) {
            <mat-option [value]="t.klucz">{{ t.nazwa }}</mat-option>
          }
        </mat-select>
        <mat-error>{{ blad('typ', 'Wybierz typ pola.') }}</mat-error>
      </mat-form-field>
      <mat-form-field appearance="outline">
        <mat-label i18n>Grupa (sekcja formularza)</mat-label>
        <input matInput formControlName="grupa" maxlength="100" />
      </mat-form-field>
      <mat-checkbox formControlName="wymagane" i18n>Wymagane</mat-checkbox>
      <mat-checkbox formControlName="wrazliwe" i18n>Wrażliwe (szyfrowane, niezmienne)</mat-checkbox>
      <mat-checkbox formControlName="przeszukiwalne" i18n>
        Przeszukiwalne (filtr i sortowanie na liście)
      </mat-checkbox>
      @if (blad('przeszukiwalne', ''); as b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      <mkp-opcje-edytor
        [schemat]="schematOpcji()"
        [celeReferencji]="katalog().celeReferencji"
        [(stan)]="stanOpcji"
      />
      @if (blad('opcje', ''); as b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      @if (mozeMiecDomyslna()) {
        @if (typ() === 'bool') {
          <mat-form-field appearance="outline">
            <mat-label i18n>Wartość domyślna</mat-label>
            <mat-select formControlName="domyslna">
              <mat-option value="" i18n>brak</mat-option>
              <mat-option value="true" i18n>Tak</mat-option>
              <mat-option value="false" i18n>Nie</mat-option>
            </mat-select>
          </mat-form-field>
        } @else if (typ() === 'choice') {
          <mat-form-field appearance="outline">
            <mat-label i18n>Wartość domyślna</mat-label>
            <mat-select formControlName="domyslna">
              <mat-option value="" i18n>brak</mat-option>
              @for (w of wartosciSlownika(); track w) {
                <mat-option [value]="w">{{ w }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
        } @else {
          <mat-form-field appearance="outline">
            <mat-label i18n>Wartość domyślna</mat-label>
            <input
              matInput
              formControlName="domyslna"
              [type]="typ() === 'date' ? 'date' : 'text'"
            />
            <mat-error>{{ blad('domyslna', '') }}</mat-error>
          </mat-form-field>
        }
        @if (blad('domyslna', ''); as b) {
          <p class="blad" role="alert">{{ b }}</p>
        }
      }
      @if (blad('typ', ''); as b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      @for (b of bledySerwera()?.bledyOgolne ?? []; track b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      @if (bledySerwera()?.komunikat; as k) {
        <p class="blad" role="alert">{{ k }}</p>
      }
      <div class="akcje">
        <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Zapisz</button>
        <button mat-button type="button" (click)="anuluj.emit()" i18n>Anuluj</button>
      </div>
    </form>
  `,
  styles: `
    form {
      display: flex;
      flex-direction: column;
      gap: 8px;
      max-width: 480px;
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
export class DefinicjaFormularz {
  private readonly fb = new FormBuilder().nonNullable;

  readonly katalog = input.required<KatalogTypow>();
  readonly typEncji = input.required<string>();
  /** Edytowana definicja; `null` = nowa. */
  readonly definicja = input<Definicja | null>(null);
  readonly bledySerwera = input<BladZSerwera | null>(null);
  readonly trwa = input(false);
  readonly zapisz = output<ZapisDefinicji>();
  readonly anuluj = output<void>();

  protected readonly form = this.fb.group({
    klucz: ['', [Validators.required, Validators.pattern(WZORZEC_KLUCZA)]],
    etykieta: ['', [Validators.required, Validators.maxLength(100)]],
    typ: ['', Validators.required],
    grupa: [''],
    wymagane: [false],
    wrazliwe: [false],
    przeszukiwalne: [false],
    domyslna: [''],
  });

  protected readonly stanOpcji = signal<StanOpcji>({});
  protected readonly typ = signal('');
  private readonly wyslano = signal(false);

  protected readonly naglowek = computed(() =>
    this.definicja() ? $localize`Edycja pola własnego` : $localize`Nowe pole własne`,
  );
  protected readonly schematOpcji = computed(
    () => this.katalog().typy.find((t) => t.klucz === this.typ())?.schematOpcji ?? null,
  );
  protected mozeMiecDomyslna(): boolean {
    return TYPY_Z_DOMYSLNA.has(this.typ()) && !this.form.controls.wrazliwe.value;
  }

  constructor() {
    effect(() => {
      const d = this.definicja();
      untracked(() => this.wczytaj(d));
    });
    this.form.controls.typ.valueChanges.subscribe((t) => {
      this.typ.set(t);
      this.stanOpcji.set(stanZOpcji(this.opisy(), null));
      this.form.controls.domyslna.setValue('');
    });
    this.form.controls.wrazliwe.valueChanges.subscribe((w) => {
      if (w) {
        this.form.controls.przeszukiwalne.setValue(false);
        this.form.controls.domyslna.setValue('');
      }
    });
  }

  private wczytaj(d: Definicja | null): void {
    {
      this.form.reset({
        klucz: d?.klucz ?? '',
        etykieta: d?.etykieta ?? '',
        typ: d?.typ ?? '',
        grupa: d?.grupa ?? '',
        wymagane: d?.wymagane ?? false,
        wrazliwe: d?.wrazliwe ?? false,
        przeszukiwalne: d?.przeszukiwalne ?? false,
        domyslna: d?.domyslna === null || d?.domyslna === undefined ? '' : String(d.domyslna),
      });
      // Klucz, typ i wrażliwość są niezmienne po utworzeniu.
      for (const c of [
        this.form.controls.klucz,
        this.form.controls.typ,
        this.form.controls.wrazliwe,
      ]) {
        if (d) {
          c.disable();
        } else {
          c.enable();
        }
      }
      this.typ.set(d?.typ ?? '');
      this.stanOpcji.set(stanZOpcji(this.opisy(), d?.opcje));
      this.wyslano.set(false);
    }
  }

  protected wartosciSlownika(): string[] {
    const wiersze = (this.stanOpcji()['wartosci'] ?? []) as Record<string, string>[];
    return Array.isArray(wiersze)
      ? wiersze.map((w) => (w['wartosc'] ?? '').trim()).filter((w) => w.length > 0)
      : [];
  }

  /** Komunikat błędu pola: serwerowy (po nazwie) lub lokalny po próbie wysłania. */
  protected blad(pole: string, lokalny: string): string {
    const serwer = this.bledySerwera()?.bledyPol[pole];
    if (serwer && serwer.length > 0) {
      return serwer.join(' ');
    }
    const kontrolka = (this.form.controls as Record<string, { invalid: boolean }>)[pole];
    return this.wyslano() && kontrolka?.invalid ? lokalny : '';
  }

  protected wyslij(): void {
    this.wyslano.set(true);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      return;
    }
    const v = this.form.getRawValue();
    const opcje = opcjeZeStanu(this.opisy(), this.stanOpcji());
    const domyslna = this.mozeMiecDomyslna() ? this.domyslnaZTekstu(v.domyslna) : null;
    const wspolne = {
      etykieta: v.etykieta.trim(),
      wymagane: v.wymagane,
      grupa: v.grupa.trim() === '' ? null : v.grupa.trim(),
      opcje,
      domyslna,
      przeszukiwalne: v.przeszukiwalne,
    };
    this.zapisz.emit({
      dane: this.definicja()
        ? wspolne
        : {
            ...wspolne,
            typEncji: this.typEncji(),
            klucz: v.klucz.trim(),
            typ: v.typ,
            wrazliwe: v.wrazliwe,
          },
    });
  }

  private opisy(): DeskryptorOpcji[] {
    return deskryptory(this.schematOpcji());
  }

  private domyslnaZTekstu(tekst: string): unknown {
    const t = tekst.trim();
    if (t === '') {
      return null;
    }
    switch (this.typ()) {
      case 'bool':
        return t === 'true';
      case 'integer':
      case 'decimal':
        return Number(t.replace(',', '.'));
      default:
        return t;
    }
  }
}

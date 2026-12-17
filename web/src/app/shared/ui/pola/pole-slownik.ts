import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  forwardRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';

/** Pozycja słownika w języku użytkownika (`GET /api/v1/slowniki/{kod}/pozycje`, ADR-068). */
export interface PozycjaSlownikaWidok {
  kod: string;
  etykieta: string;
  kolejnosc: number;
  aktywna: boolean;
  kolor: string | null;
  wartosc: string | null;
}

/**
 * Renderer pola typu `slownik` (`lookupSource` = kod słownika własnego lub wbudowanego). Opcje pochodzą z serwera (tłumaczone wg języka
 * żądania); zapisana wartość spoza aktywnych pozycji (pozycja dezaktywowana później) jest pokazywana, ale nie da się jej wybrać ponownie.
 */
@Component({
  selector: 'mkp-pole-slownik',
  imports: [MatFormFieldModule, MatSelectModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PoleSlownik), multi: true },
  ],
  template: `
    <mat-form-field appearance="outline">
      <mat-label>{{ etykieta() }}</mat-label>
      <mat-select
        [value]="wartosc()"
        [disabled]="wylaczone()"
        [required]="wymagane()"
        (selectionChange)="wybrano($event.value)"
        (closed)="onTouched()"
      >
        @if (!wymagane()) {
          <mat-option value="">—</mat-option>
        }
        @for (o of opcje(); track o.kod) {
          @if (o.aktywna || o.kod === wartosc()) {
            <mat-option [value]="o.kod" [disabled]="!o.aktywna">
              @if (o.kolor) {
                <span class="kolor" [style.background]="o.kolor" aria-hidden="true"></span>
              }
              {{ o.etykieta }}
            </mat-option>
          }
        }
      </mat-select>
      <mat-error>{{ blad() }}</mat-error>
    </mat-form-field>
  `,
  styles: `
    .kolor {
      display: inline-block;
      width: 0.75rem;
      height: 0.75rem;
      border-radius: 50%;
      margin-inline-end: 0.5rem;
    }
  `,
})
export class PoleSlownik implements ControlValueAccessor, OnInit {
  private readonly http = inject(HttpClient);

  readonly etykieta = input.required<string>();
  readonly zrodlo = input<string | null>(null);
  readonly wymagane = input(false);
  readonly blad = input('');

  protected readonly wartosc = signal('');
  protected readonly opcje = signal<PozycjaSlownikaWidok[]>([]);
  protected readonly wylaczone = signal(false);

  private onChange: (v: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  async ngOnInit(): Promise<void> {
    const kod = this.zrodlo();
    if (!kod) {
      return;
    }
    try {
      // `wszystkie=true`: nieaktywne pozycje są potrzebne do wyświetlenia starych wartości (wybór blokuje `disabled`).
      const pozycje = await firstValueFrom(
        this.http.get<PozycjaSlownikaWidok[]>(
          `/api/v1/slowniki/${encodeURIComponent(kod)}/pozycje`,
          { params: { wszystkie: 'true' } },
        ),
      );
      this.opcje.set(pozycje);
    } catch {
      // Brak słownika lub uprawnienia — pole bez opcji (backend i tak waliduje wartość).
      this.opcje.set([]);
    }
  }

  writeValue(v: string | null): void {
    this.wartosc.set(v ?? '');
  }

  registerOnChange(fn: (v: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(wylaczone: boolean): void {
    this.wylaczone.set(wylaczone);
  }

  protected wybrano(kod: string): void {
    this.wartosc.set(kod);
    this.onChange(kod);
  }
}

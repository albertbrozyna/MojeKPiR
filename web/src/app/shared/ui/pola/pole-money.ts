import { ChangeDetectionStrategy, Component, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { OpcjaPola } from '../../../core/ui-engine/models';
import { WartoscMoney } from '../../../core/ui-engine/engine';

/** Renderer pola własnego `money`: kwota + waluta (lista dozwolonych walut z opcji definicji lub wolny kod ISO). */
@Component({
  selector: 'mkp-pole-money',
  imports: [MatFormFieldModule, MatInputModule, MatSelectModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PoleMoney), multi: true },
  ],
  template: `
    <div class="money" role="group" [attr.aria-label]="etykieta()">
      <mat-form-field appearance="outline" class="kwota">
        <mat-label>{{ etykieta() }}</mat-label>
        <input
          matInput
          inputmode="decimal"
          [value]="wartosc().kwota"
          [disabled]="wylaczone()"
          [required]="wymagane()"
          (input)="zmienKwote($any($event.target).value)"
          (blur)="onTouched()"
        />
        <mat-error>{{ blad() }}</mat-error>
      </mat-form-field>
      @if (waluty(); as lista) {
        <mat-form-field appearance="outline" class="waluta">
          <mat-label i18n>Waluta</mat-label>
          <mat-select
            [value]="wartosc().waluta"
            [disabled]="wylaczone()"
            (selectionChange)="zmienWalute($event.value)"
          >
            @for (o of lista; track o.value) {
              <mat-option [value]="o.value">{{ o.label }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
      } @else {
        <mat-form-field appearance="outline" class="waluta">
          <mat-label i18n>Waluta</mat-label>
          <input
            matInput
            maxlength="3"
            [value]="wartosc().waluta"
            [disabled]="wylaczone()"
            (input)="zmienWalute($any($event.target).value)"
            (blur)="onTouched()"
          />
        </mat-form-field>
      }
    </div>
  `,
  styles: `
    .money {
      display: flex;
      gap: 8px;
    }
    .kwota {
      flex: 1;
    }
    .waluta {
      width: 120px;
    }
  `,
})
export class PoleMoney implements ControlValueAccessor {
  readonly etykieta = input.required<string>();
  readonly waluty = input<OpcjaPola[] | null>(null);
  readonly wymagane = input(false);
  readonly blad = input('');

  protected readonly wartosc = signal<WartoscMoney>({ kwota: '', waluta: 'PLN' });
  protected readonly wylaczone = signal(false);

  private onChange: (v: WartoscMoney) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  writeValue(v: WartoscMoney | null): void {
    this.wartosc.set({ kwota: v?.kwota ?? '', waluta: v?.waluta ?? 'PLN' });
  }

  registerOnChange(fn: (v: WartoscMoney) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(wylaczone: boolean): void {
    this.wylaczone.set(wylaczone);
  }

  protected zmienKwote(kwota: string): void {
    this.ustaw({ ...this.wartosc(), kwota });
  }

  protected zmienWalute(waluta: string): void {
    this.ustaw({ ...this.wartosc(), waluta });
  }

  private ustaw(v: WartoscMoney): void {
    this.wartosc.set(v);
    this.onChange(v);
  }
}

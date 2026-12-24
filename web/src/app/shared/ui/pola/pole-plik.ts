import { ChangeDetectionStrategy, Component, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

/** Zawartość pliku jako Base64 (bez prefiksu `data:`). */
export function naBase64(bufor: ArrayBuffer): string {
  let tekst = '';
  for (const b of new Uint8Array(bufor)) {
    tekst += String.fromCharCode(b);
  }
  return btoa(tekst);
}

/** Renderer pola `file`: mały plik (np. certyfikat) przesyłany w formularzu jako Base64; wartość nigdy nie wraca z serwera. */
@Component({
  selector: 'mkp-pole-plik',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PolePlik), multi: true }],
  template: `
    <label>
      <span>{{ etykieta() }}</span>
      <input
        #plik
        type="file"
        [disabled]="wylaczone()"
        [required]="wymagane()"
        [attr.aria-invalid]="blad() ? true : null"
        (change)="wybrano(plik.files?.[0])"
        (blur)="onTouched()"
      />
    </label>
    @if (blad(); as b) {
      <p class="blad" role="alert">{{ b }}</p>
    }
  `,
  styles: `
    label {
      display: flex;
      flex-direction: column;
      gap: 4px;
      margin-bottom: 16px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PolePlik implements ControlValueAccessor {
  readonly etykieta = input.required<string>();
  readonly wymagane = input(false);
  readonly blad = input('');

  protected readonly wylaczone = signal(false);
  private onChange: (v: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  writeValue(): void {
    // Przeglądarka nie pozwala ustawić wybranego pliku, a serwer nigdy go nie zwraca.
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

  protected async wybrano(plik: File | undefined): Promise<void> {
    this.onChange(plik ? naBase64(await plik.arrayBuffer()) : '');
  }
}

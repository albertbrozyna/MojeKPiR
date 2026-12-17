import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

export interface WierszTlumaczenia {
  jezyk: string;
  tekst: string;
}

/** Słownik `język → tekst` jako lista wierszy (puste wiersze są pomijane przy zapisie). */
export function doSlownika(wiersze: WierszTlumaczenia[]): Record<string, string> {
  const wynik: Record<string, string> = {};
  for (const w of wiersze) {
    const jezyk = w.jezyk.trim();
    const tekst = w.tekst.trim();
    if (jezyk && tekst) {
      wynik[jezyk] = tekst;
    }
  }
  return wynik;
}

export function doWierszy(slownik: Record<string, string> | null | undefined): WierszTlumaczenia[] {
  return Object.entries(slownik ?? {}).map(([jezyk, tekst]) => ({ jezyk, tekst }));
}

/** Edytor tłumaczeń tekstu z danych (nazwa słownika, etykieta pozycji) — dowolne języki, bez zmian w kodzie (ADR-064). */
@Component({
  selector: 'mkp-tlumaczenia-edytor',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset class="tlumaczenia">
      <legend>{{ legenda() }}</legend>
      @for (w of wiersze(); track $index; let i = $index) {
        <div class="wiersz">
          <mat-form-field appearance="outline" class="jezyk">
            <mat-label i18n>Język</mat-label>
            <input
              matInput
              maxlength="16"
              [value]="w.jezyk"
              (input)="zmien(i, 'jezyk', $any($event.target).value)"
            />
          </mat-form-field>
          <mat-form-field appearance="outline" class="tekst">
            <mat-label i18n>Tekst</mat-label>
            <input
              matInput
              maxlength="200"
              [value]="w.tekst"
              (input)="zmien(i, 'tekst', $any($event.target).value)"
            />
          </mat-form-field>
          <button mat-button type="button" (click)="usun(i)" i18n>Usuń</button>
        </div>
      }
      <button mat-button type="button" (click)="dodaj()" i18n>Dodaj tłumaczenie</button>
    </fieldset>
  `,
  styles: `
    .tlumaczenia {
      border: none;
      padding: 0;
    }
    .wiersz {
      display: flex;
      gap: 0.5rem;
      align-items: baseline;
      flex-wrap: wrap;
    }
    .jezyk {
      width: 7rem;
    }
    .tekst {
      flex: 1;
      min-width: 12rem;
    }
  `,
})
export class TlumaczeniaEdytor {
  readonly legenda = input.required<string>();
  readonly wiersze = input<WierszTlumaczenia[]>([]);
  readonly zmiana = output<WierszTlumaczenia[]>();

  protected zmien(i: number, pole: keyof WierszTlumaczenia, wartosc: string): void {
    this.zmiana.emit(this.wiersze().map((w, j) => (j === i ? { ...w, [pole]: wartosc } : w)));
  }

  protected dodaj(): void {
    this.zmiana.emit([...this.wiersze(), { jezyk: '', tekst: '' }]);
  }

  protected usun(i: number): void {
    this.zmiana.emit(this.wiersze().filter((_, j) => j !== i));
  }
}

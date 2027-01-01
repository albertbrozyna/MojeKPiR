import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { KolumnaMeta, PoleMeta } from '../../core/uklady/uklad-model';
import { UkladEdytor } from './uklad-edytor';

/**
 * Przełącznik „Dostosuj widok” + edytor układu (ADR-062). Każdy ekran generowany z metadanych dostaje edytor, dokładając jeden znacznik
 * z kluczem zasobu — bez własnej logiki układu. Po zapisie ekran przeładowuje metadane (`zapisano`).
 */
@Component({
  selector: 'mkp-dostosuj-widok',
  imports: [MatButtonModule, UkladEdytor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      mat-stroked-button
      type="button"
      (click)="otwarty.set(!otwarty())"
      [attr.aria-expanded]="otwarty()"
      i18n
    >
      Dostosuj widok
    </button>
    @if (otwarty()) {
      <mkp-uklad-edytor
        [zasob]="zasob()"
        [domyslnePola]="domyslnePola()"
        [domyslneKolumny]="domyslneKolumny()"
        [karty]="karty()"
        (zapisano)="zapisano.emit()"
        (zamknij)="otwarty.set(false)"
      />
    }
  `,
})
export class DostosujWidok {
  readonly zasob = input.required<string>();
  readonly domyslnePola = input<PoleMeta[]>([]);
  readonly domyslneKolumny = input<KolumnaMeta[]>([]);
  /** Układ kart pulpitu: karta to kolumna listy bez szerokości i wyrównania. */
  readonly karty = input(false);
  readonly zapisano = output<void>();

  protected readonly otwarty = signal(false);
}

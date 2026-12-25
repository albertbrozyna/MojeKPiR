import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { TerminHarmonogramu } from './cykliczne-modele';

/** Najbliższe faktury harmonogramu; na karcie także pomijanie pojedynczych terminów. */
@Component({
  selector: 'mkp-terminy-lista',
  imports: [MatButtonModule, DataPipe, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ol>
      @for (t of terminy(); track t.termin) {
        <li>
          <div [class.pominiety]="t.pominiety">
            <strong>{{ t.dataWystawienia | data }}</strong>
            @if (t.brutto) {
              : <strong>{{ t.brutto | kwota: t.waluta }}</strong>
              <ng-container i18n>brutto</ng-container> ({{ t.netto | kwota: t.waluta }}
              <ng-container i18n>netto</ng-container>)
            }
          </div>
          @if (t.pominiety) {
            <div i18n>Termin pominięty — faktura nie powstanie.</div>
          } @else {
            @if (t.zalegly) {
              <div i18n>Termin minął {{ t.termin | data }}. Powstanie szkic z dzisiejszą datą.</div>
            }
            @for (p of t.pozycje; track $index) {
              <div class="tresc">{{ p.nazwa }}, {{ p.ilosc }} {{ p.jednostka }}</div>
            }
            @if (t.uwagi) {
              <div class="tresc">{{ t.uwagi }}</div>
            }
            @if (t.terminPlatnosci) {
              <div class="tresc">
                <ng-container i18n>Sprzedaż</ng-container> {{ t.dataSprzedazy | data }},
                <ng-container i18n>zapłata do</ng-container> {{ t.terminPlatnosci | data }}
              </div>
            }
            @for (o of t.ostrzezenia; track o) {
              <div role="note">{{ o }}</div>
            }
            @if (t.blad) {
              <div class="blad" role="note">{{ t.blad }}</div>
            }
          }
          @if (pomijanie()) {
            <button
              mat-button
              type="button"
              [disabled]="trwa()"
              [attr.aria-label]="opis(t)"
              (click)="przelacz.emit(t)"
            >
              @if (t.pominiety) {
                <ng-container i18n>Przywróć termin</ng-container>
              } @else {
                <ng-container i18n>Pomiń termin</ng-container>
              }
            </button>
          }
        </li>
      } @empty {
        <li class="puste" i18n>Nie ma kolejnych terminów.</li>
      }
    </ol>
  `,
  styles: `
    ol {
      padding-left: 24px;
    }
    li {
      padding: 6px 0;
    }
    .puste {
      list-style: none;
    }
    .pominiety {
      text-decoration: line-through;
    }
    .tresc {
      color: var(--mat-sys-on-surface-variant);
      overflow-wrap: anywhere;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class TerminyLista {
  readonly terminy = input.required<TerminHarmonogramu[]>();
  readonly pomijanie = input(false);
  readonly trwa = input(false);
  readonly przelacz = output<TerminHarmonogramu>();

  private readonly data = new DataPipe();

  protected opis(t: TerminHarmonogramu): string {
    const dzien = this.data.transform(t.dataWystawienia);
    return t.pominiety
      ? $localize`Przywróć termin ${dzien}:dzien:`
      : $localize`Pomiń termin ${dzien}:dzien:`;
  }
}

import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { PozycjaRyczaltu, etykietaStopy } from './ryczalt-modele';

/** Podział przychodu, odliczeń i podatku na stopy ryczałtu. */
@Component({
  selector: 'mkp-ryczalt-stawki',
  imports: [KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      class="przewijana"
      role="region"
      tabindex="0"
      aria-label="Podział na stawki"
      i18n-aria-label
    >
      <table>
        <caption i18n>
          Podział na stawki
        </caption>
        <thead>
          <tr>
            <th scope="col" i18n>Stawka</th>
            <th scope="col" class="kwota" i18n>Przychód</th>
            <th scope="col" class="kwota" i18n>Odliczenia</th>
            <th scope="col" class="kwota" i18n>Podstawa</th>
            <th scope="col" class="kwota" i18n>Podatek</th>
          </tr>
        </thead>
        <tbody>
          @for (p of pozycje(); track p.stopa) {
            <tr>
              <th scope="row">{{ stopa(p.stopa) }}</th>
              <td class="kwota">{{ p.przychod | kwota }}</td>
              <td class="kwota">{{ p.odliczenia | kwota }}</td>
              <td class="kwota">{{ p.podstawa | kwota }}</td>
              <td class="kwota">{{ p.podatek | kwota }}</td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .przewijana {
      overflow-x: auto;
    }
    caption {
      text-align: left;
      font: var(--mat-sys-title-medium);
    }
    th,
    td {
      padding: 4px 12px 4px 0;
      text-align: left;
      white-space: nowrap;
    }
    .kwota {
      text-align: right;
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class RyczaltStawki {
  readonly pozycje = input.required<PozycjaRyczaltu[]>();
  protected readonly stopa = etykietaStopy;
}

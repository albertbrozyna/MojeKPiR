import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { LeasingPojazdu } from '../../core/pojazdy/pojazdy.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

/** Harmonogram umowy leasingu: podział rat do przepisania z faktury i część będąca kosztem. Wszystko liczy serwer. */
@Component({
  selector: 'mkp-leasing-pojazdu',
  imports: [DataPipe, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (leasing(); as l) {
      @if (l.umowa; as u) {
        <h2 i18n>Umowa leasingu</h2>
        <p>
          {{ u.finansujacy }}, {{ u.numer }} ·
          <ng-container i18n
            >oprocentowanie z umowy: {{ l.oprocentowanieProc }}% rocznie</ng-container
          >
          · <ng-container i18n>opłaty razem:</ng-container> {{ l.sumaOplat | kwota }} ·
          <ng-container i18n>w tym odsetki:</ng-container> {{ l.sumaOdsetek | kwota }} ·
          <ng-container i18n>koszt podatkowy:</ng-container> {{ l.sumaKosztow | kwota }}
        </p>
        @for (t of l.uwagi; track t) {
          <p role="note">{{ t }}</p>
        }
        <details>
          <summary i18n>Harmonogram opłat</summary>
          <p i18n>
            Gdy rata na fakturze jest inna, bo zmieniło się oprocentowanie, wpisz kwoty z faktury.
          </p>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Harmonogram opłat leasingowych"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Opłata</th>
                  <th scope="col" i18n>Termin</th>
                  <th scope="col" class="kwota" i18n>Kapitał netto</th>
                  <th scope="col" class="kwota" i18n>Odsetki netto</th>
                  <th scope="col" class="kwota" i18n>Do zapłaty brutto</th>
                  <th scope="col" class="kwota" i18n>Koszt podatkowy</th>
                </tr>
              </thead>
              <tbody>
                @for (o of l.oplaty; track $index) {
                  <tr>
                    <td>{{ o.etykieta }}</td>
                    <td>{{ o.termin | data }}</td>
                    <td class="kwota">{{ o.kapital | kwota }}</td>
                    <td class="kwota">{{ o.odsetki | kwota }}</td>
                    <td class="kwota">{{ o.brutto | kwota }}</td>
                    <td class="kwota">
                      @if (o.koszt !== null) {
                        {{ o.koszt | kwota }}
                      } @else {
                        –
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </details>
      }
    }
  `,
  styles: `
    .kwota {
      text-align: right;
    }
  `,
})
export class LeasingPojazduKarta {
  readonly leasing = input.required<LeasingPojazdu | null>();
}

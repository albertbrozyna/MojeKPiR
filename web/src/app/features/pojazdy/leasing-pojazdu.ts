import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { LeasingPojazdu } from '../../core/pojazdy/pojazdy.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { STAN_SZABLONU, SzablonZakupu } from '../zakupy/zakup-formularz';

/** Harmonogram umowy leasingu: podział rat do przepisania z faktury i część będąca kosztem. Wszystko liczy serwer. */
@Component({
  selector: 'mkp-leasing-pojazdu',
  imports: [DataPipe, KwotaPipe, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (leasing(); as l) {
      @if (l.umowa; as u) {
        <h2 i18n>Umowa leasingu</h2>
        <p>
          {{ u.finansujacy }}, {{ u.numer }} ·
          <ng-container i18n>oprocentowanie z umowy: {{ oprocentowanie() }}% rocznie</ng-container>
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
                  <th scope="col"><span class="cdk-visually-hidden" i18n>Działania</span></th>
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
                    <td>
                      @if (o.koszt !== null) {
                        <button
                          mat-button
                          type="button"
                          [attr.aria-label]="etykietaFaktury(o.etykieta)"
                          (click)="wpiszFakture(o)"
                          i18n
                        >
                          Wpisz fakturę
                        </button>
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
  private readonly router = inject(Router);

  readonly pojazdId = input.required<string>();
  readonly leasing = input.required<LeasingPojazdu | null>();

  protected readonly oprocentowanie = computed(() =>
    (this.leasing()?.oprocentowanieProc ?? '').replace('.', ','),
  );

  protected etykietaFaktury(oplata: string): string {
    return $localize`Wpisz fakturę: ${oplata}`;
  }

  /** Otwiera nowy zakup z podziałem opłaty na części; numer, daty i kwoty użytkownik porównuje z fakturą. */
  protected async wpiszFakture(o: LeasingPojazdu['oplaty'][number]): Promise<void> {
    const umowa = this.leasing()!.umowa!;
    const czesc = (wydatek: string, opis: string, netto: string, vat: string) => ({
      opis,
      kategoria: 'uslugi_obce',
      netto,
      stawkaVat: String(Number(umowa['stawkaVatProc'])),
      vat,
      przypisanie: { obiektId: this.pojazdId(), wydatek: `pojazd.${wydatek}` },
    });
    const nazwa = $localize`Leasing ${umowa.numer}, ${o.etykieta}`;
    const szablon: SzablonZakupu = {
      naglowek: { terminPlatnosci: o.termin },
      pozycje: [
        czesc('leasing_kapital', $localize`${nazwa} – kapitał`, o.kapital, o.vatKapital),
        czesc('leasing_odsetki', $localize`${nazwa} – odsetki`, o.odsetki, o.vatOdsetki),
      ].filter((p) => Number(p.netto) !== 0),
    };
    await this.router.navigate(['/zakupy/nowy'], { state: { [STAN_SZABLONU]: szablon } });
  }
}

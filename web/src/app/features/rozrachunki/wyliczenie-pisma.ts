import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { WyliczeniePisma } from './rozrachunki-modele';

/** Wyliczenie noty lub wezwania: należności, okresy odsetek, rekompensata i suma. */
@Component({
  selector: 'mkp-wyliczenie-pisma',
  imports: [KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let w = wyliczenie();
    <ul>
      @for (p of w.pozycje; track p.rozrachunekId) {
        <li>
          {{ p.numer }} (<ng-container i18n>termin</ng-container> {{ p.termin }}):
          <ng-container i18n>zaległość</ng-container> {{ p.saldo | kwota: w.waluta }}
          <ul>
            @for (o of p.okresy; track o.od) {
              <li>
                {{ o.od }} – {{ o.do }}, <ng-container i18n>dni:</ng-container> {{ o.dni }},
                {{ o.procent.replace('.', ',') }}% <ng-container i18n>od</ng-container>
                {{ o.zaleglosc | kwota: w.waluta }} = {{ o.odsetki | kwota: w.waluta }}
              </li>
            }
            @if (p.rekompensata; as r) {
              <li>
                <ng-container i18n>Rekompensata:</ng-container> {{ r.euro }} EUR × {{ r.kurs }} ({{
                  r.tabelaNbp
                }}) = {{ r.kwota | kwota: w.waluta }}
              </li>
            }
          </ul>
        </li>
      }
    </ul>
    <p>
      <ng-container i18n>Odsetki:</ng-container> {{ w.odsetki | kwota: w.waluta }},
      <ng-container i18n>rekompensata:</ng-container> {{ w.rekompensata | kwota: w.waluta }}.
      <strong><ng-container i18n>Do zapłaty:</ng-container> {{ w.razem | kwota: w.waluta }}</strong>
      &ngsp;<ng-container i18n>do dnia</ng-container> {{ w.terminZaplaty }}
    </p>
  `,
})
export class WyliczeniePismaWidok {
  readonly wyliczenie = input.required<WyliczeniePisma>();
}

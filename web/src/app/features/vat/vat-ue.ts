import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Informacje podsumowujące VAT-UE roku z metadanych (układ `vat.ue.lista`) — tylko miesiące, w których jest co wykazać. */
@Component({
  selector: 'mkp-vat-ue',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Informacje VAT-UE</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Lista pokazuje miesiące z transakcjami z firmami z innych państw UE. Za miesiąc bez takich
          transakcji informacji się nie składa.
        </p>
        <a mat-button routerLink="/vat/ewidencja" i18n>Ewidencja VAT</a>
        <mkp-dostosuj-widok zasob="vat.ue.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/vat/ue/metadane-listy"
            daneUrl="/api/v1/vat/ue"
            kluczPreferencji="vat-ue"
            linkWiersza="/vat/ue"
            kluczWiersza="miesiac"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class VatUe {
  protected readonly odswiez = signal(0);
}

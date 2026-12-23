import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Lista faktur sprzedaży z metadanych (`faktury/metadane-listy`) z edytorem układu `faktura.lista`. */
@Component({
  selector: 'mkp-faktury-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktury sprzedaży</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/faktury/nowa" i18n>Nowa faktura</a>
        <a mat-button routerLink="/faktury/nowa" [queryParams]="{ typ: 'FZAL' }" i18n
          >Nowa zaliczkowa</a
        >
        <a mat-button routerLink="/faktury/nowa" [queryParams]="{ typ: 'PRO' }" i18n
          >Nowa proforma</a
        >
        <mkp-dostosuj-widok zasob="faktura.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/faktury/metadane-listy"
            daneUrl="/api/v1/faktury"
            kluczPreferencji="faktury"
            linkWiersza="/faktury"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class FakturyLista {
  protected readonly odswiez = signal(0);
}

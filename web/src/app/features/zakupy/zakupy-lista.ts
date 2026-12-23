import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Lista dokumentów zakupu z metadanych (`zakupy/metadane-listy`) z edytorem układu `zakup.lista`. */
@Component({
  selector: 'mkp-zakupy-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Dokumenty zakupu</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/zakupy/nowy" i18n>Nowa faktura zakupu</a>
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'RACH' }" i18n
          >Nowy rachunek</a
        >
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'PAR' }" i18n
          >Nowy paragon z NIP</a
        >
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'FZK' }" i18n>Nowa korekta</a>
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'DW' }" i18n
          >Nowy dowód wewnętrzny</a
        >
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'NOTA' }" i18n>Nowa nota</a>
        <a mat-button routerLink="/zakupy/nowy" [queryParams]="{ typ: 'WB' }" i18n
          >Nowa opłata bankowa</a
        >
        <a mat-button routerLink="/kategorie-kosztow" i18n>Kategorie kosztów</a>
        <mkp-dostosuj-widok zasob="zakup.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/zakupy/metadane-listy"
            daneUrl="/api/v1/zakupy"
            kluczPreferencji="zakupy"
            linkWiersza="/zakupy"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class ZakupyLista {
  protected readonly odswiez = signal(0);
}

import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { PolaczenieKsefPanel } from './polaczenie-ksef';

/** KSeF (06b): połączenie firmy, wysyłki faktur i sesje; listy z układów `ksef.wysylki` i `ksef.sesje`. */
@Component({
  selector: 'mkp-ksef',
  imports: [MatCardModule, DostosujWidok, DynamicList, PolaczenieKsefPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>KSeF</h1></mat-card-header>
      <mat-card-content>
        <mkp-polaczenie-ksef (zlecono)="ponow()" />
        <h2 i18n>Wysyłki faktur</h2>
        <mkp-dostosuj-widok zasob="ksef.wysylki" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ksef/wysylki/metadane-listy"
            daneUrl="/api/v1/ksef/wysylki"
            kluczPreferencji="ksef-wysylki"
            linkWiersza="/ksef/wysylki"
          />
        }
        <h2 i18n>Sesje</h2>
        <mkp-dostosuj-widok zasob="ksef.sesje" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ksef/sesje/metadane-listy"
            daneUrl="/api/v1/ksef/sesje"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class Ksef {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

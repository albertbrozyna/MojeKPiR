import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Faktury cykliczne (etap 24) z metadanych, układ `faktury_cykliczne.lista`. */
@Component({
  selector: 'mkp-harmonogramy-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Faktury cykliczne</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Program przygotuje w ustalonym dniu szkic faktury i da Ci znać. Do KSeF wysyłasz ją
          samodzielnie.
        </p>
        <a mat-flat-button routerLink="/faktury-cykliczne/nowy" i18n>Dodaj fakturę cykliczną</a>
        <mkp-dostosuj-widok zasob="faktury_cykliczne.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/faktury-cykliczne/metadane-listy"
            daneUrl="/api/v1/faktury-cykliczne"
            kluczPreferencji="faktury-cykliczne"
            linkWiersza="/faktury-cykliczne"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class HarmonogramyLista {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

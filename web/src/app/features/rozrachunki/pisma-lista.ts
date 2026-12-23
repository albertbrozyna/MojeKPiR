import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Noty odsetkowe i wezwania do zapłaty z metadanych, układ `windykacja.lista`. */
@Component({
  selector: 'mkp-pisma-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Noty i wezwania</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/windykacja/nowe" i18n>Nowe pismo</a>
        <a mat-button routerLink="/rozrachunki" i18n>Rozrachunki</a>
        <mkp-dostosuj-widok zasob="windykacja.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/windykacja/pisma/metadane-listy"
            daneUrl="/api/v1/windykacja/pisma"
            kluczPreferencji="windykacja"
            linkWiersza="/windykacja"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class PismaLista {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

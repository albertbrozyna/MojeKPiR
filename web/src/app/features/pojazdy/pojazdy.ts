import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Pojazdy firmy z bieżącym odliczeniem VAT i częścią będącą kosztem; układ `pojazd.lista`. */
@Component({
  selector: 'mkp-pojazdy',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Pojazdy</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/pojazdy/nowy" i18n>Dodaj pojazd</a>
        <mkp-dostosuj-widok zasob="pojazd.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/pojazdy/metadane-listy"
            daneUrl="/api/v1/pojazdy"
            kluczPreferencji="pojazdy"
            linkWiersza="/pojazdy"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class Pojazdy {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

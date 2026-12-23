import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Płatności (11a) z metadanych, układ `platnosci.lista`. */
@Component({
  selector: 'mkp-platnosci-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Płatności</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/platnosci/nowa" i18n>Zarejestruj płatność</a>
        <a mat-button routerLink="/rozrachunki" i18n>Rozrachunki</a>
        <a mat-button routerLink="/roznice-kursowe" i18n>Różnice kursowe</a>
        <mkp-dostosuj-widok zasob="platnosci.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/platnosci/metadane-listy"
            daneUrl="/api/v1/platnosci"
            kluczPreferencji="platnosci"
            linkWiersza="/platnosci"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class PlatnosciLista {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

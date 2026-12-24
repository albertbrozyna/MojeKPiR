import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Paczki przelewów (11c) z metadanych, układ `przelewy.lista`. */
@Component({
  selector: 'mkp-paczki-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Przelewy</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Program sprawdza przelewy i tworzy plik. Do banku wgrywasz go samodzielnie i tam
          zatwierdzasz płatności.
        </p>
        <a mat-flat-button routerLink="/przelewy/nowa" i18n>Przygotuj przelewy</a>
        <a mat-button routerLink="/przelewy/ustawienia" i18n>Ustawienia</a>
        <mkp-dostosuj-widok zasob="przelewy.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/paczki-przelewow/metadane-listy"
            daneUrl="/api/v1/paczki-przelewow"
            kluczPreferencji="przelewy"
            linkWiersza="/przelewy"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class PaczkiLista {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

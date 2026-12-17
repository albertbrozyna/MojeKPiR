import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../../shared/ui/dynamic-list';

/** Lista słowników firmy i wbudowanych (ADR-068); wiersz prowadzi po kodzie, bo słowniki wbudowane nie mają identyfikatora. */
@Component({
  selector: 'mkp-slowniki-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Słowniki</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Własne listy wartości (np. branże, statusy, kategorie) do wyboru w polach własnych i
          innych modułach.
        </p>
        <a mat-flat-button routerLink="/ustawienia/slowniki/nowy" i18n>Nowy słownik</a>
        <mkp-dostosuj-widok zasob="slownik.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        <!-- Zmiana licznika odtwarza listę, więc metadane (z nowym układem) są pobierane ponownie. -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/slowniki/metadane-listy"
            daneUrl="/api/v1/slowniki"
            kluczPreferencji="slowniki"
            kluczWiersza="kod"
            linkWiersza="/ustawienia/slowniki"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class SlownikiLista {
  protected readonly odswiez = signal(0);
}

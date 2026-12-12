import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

@Component({
  selector: 'mkp-kontrahenci-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Kontrahenci</h1></mat-card-header>
      <mat-card-content>
        <a mat-flat-button routerLink="/kontrahenci/nowy" i18n>Nowy kontrahent</a>
        <mkp-dostosuj-widok zasob="kontrahent.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        <!-- Zmiana licznika odtwarza listę, więc metadane (z nowym układem) są pobierane ponownie. -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kontrahenci/metadane-listy"
            daneUrl="/api/v1/kontrahenci"
            kluczPreferencji="kontrahenci"
            linkWiersza="/kontrahenci"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class KontrahenciLista {
  protected readonly odswiez = signal(0);
}

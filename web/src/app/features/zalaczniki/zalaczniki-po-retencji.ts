import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Pliki, których okres przechowywania minął; program sam ich nie usuwa. */
@Component({
  selector: 'mkp-zalaczniki-po-retencji',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Załączniki po upływie retencji</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Okres przechowywania tych plików minął. Program sam ich nie usuwa — otwórz plik i
          zdecyduj, czy go usunąć.
        </p>
        <a mat-button routerLink="/zalaczniki" i18n>Wszystkie załączniki</a>
        <mkp-dostosuj-widok zasob="zalaczniki.kandydaci" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/zalaczniki/retencja/kandydaci/metadane-listy"
            daneUrl="/api/v1/zalaczniki/retencja/kandydaci"
            linkWiersza="/zalaczniki"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class ZalacznikiPoRetencji {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Wszystkie pliki firmy dostępne dla użytkownika: wyszukiwanie, tagi, kwarantanna i kosz (układ `zalaczniki.lista`). */
@Component({
  selector: 'mkp-zalaczniki-lista',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Załączniki</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Pliki dodane do kontrahentów, katalogu, wyciągów i ustawień firmy. Nowy plik dodasz na
          karcie zasobu, do którego należy.
        </p>
        <a mat-button routerLink="/zalaczniki/po-retencji" i18n>Po upływie retencji</a>
        <mkp-dostosuj-widok zasob="zalaczniki.lista" (zapisano)="ponow()" />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/zalaczniki/metadane-listy"
            daneUrl="/api/v1/zalaczniki"
            kluczPreferencji="zalaczniki"
            linkWiersza="/zalaczniki"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
})
export class ZalacznikiLista {
  protected readonly odswiez = signal(0);

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }
}

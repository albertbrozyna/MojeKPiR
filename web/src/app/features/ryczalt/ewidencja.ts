import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Ewidencja przychodów ryczałtowca: kolumny wzoru i filtry z metadanych (układ `ryczalt.ewidencja.lista`). */
@Component({
  selector: 'mkp-ewidencja-przychodow',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ewidencja przychodów</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/ewidencja-przychodow/nowy" i18n>Nowy zapis</a>
          <a mat-stroked-button routerLink="/ewidencja-przychodow/miesiace" i18n
            >Miesiące i księgowanie</a
          >
          <a mat-stroked-button routerLink="/ryczalt" i18n>Ryczałt</a>
          <a mat-stroked-button routerLink="/ewidencja-przychodow/jpk" i18n>JPK_EWP</a>
          <mkp-dostosuj-widok
            zasob="ryczalt.ewidencja.lista"
            (zapisano)="odswiez.update((n) => n + 1)"
          />
        </div>
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ewidencja-przychodow/metadane-listy"
            daneUrl="/api/v1/ewidencja-przychodow"
            kluczPreferencji="ewidencja-przychodow"
            linkWiersza="/ewidencja-przychodow"
            [domyslneFiltry]="domyslneFiltry"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      margin-bottom: 12px;
    }
  `,
})
export class EwidencjaPrzychodow {
  protected readonly odswiez = signal(0);
  protected readonly domyslneFiltry = { rok: String(new Date().getFullYear()) };
}

import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/**
 * Ewidencje sprzedaży roku (zestawienie sprzedaży § 17, raporty fiskalne § 12; ADR-070): lista z metadanych
 * (`kpir/ewidencje/metadane-listy`, zasób układu `kpir.ewidencje.lista`) z filtrem roku i rodzaju.
 */
@Component({
  selector: 'mkp-kpir-ewidencje',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Ewidencje sprzedaży</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/kpir/ewidencje/nowa" i18n>Nowa ewidencja miesiąca</a>
          <a mat-stroked-button routerLink="/kpir/faktury-kasowe" i18n>Faktury kasowe</a>
          <mkp-dostosuj-widok
            zasob="kpir.ewidencje.lista"
            (zapisano)="odswiez.update((n) => n + 1)"
          />
        </div>
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/ewidencje/metadane-listy"
            daneUrl="/api/v1/kpir/ewidencje"
            kluczPreferencji="kpir-ewidencje"
            linkWiersza="/kpir/ewidencje"
            [domyslneFiltry]="domyslneFiltry"
          />
        }
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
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
export class KpirEwidencje {
  protected readonly odswiez = signal(0);
  protected readonly domyslneFiltry = { rok: String(new Date().getFullYear()) };
}

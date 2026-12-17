import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/**
 * Spisy z natury roku (§ 20 rozporządzenia): lista budowana z metadanych (`kpir/spisy/metadane-listy`, zasób układu `kpir.spisy.lista`),
 * przejście do formularza spisu i rozliczenia roku.
 */
@Component({
  selector: 'mkp-kpir-spisy',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Spisy z natury</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/kpir/spisy/nowy" i18n>Nowy spis</a>
          <a mat-stroked-button routerLink="/kpir/rok" i18n>Dochód roczny i zamknięcie roku</a>
          <mkp-dostosuj-widok zasob="kpir.spisy.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        </div>
        <!-- Zmiana licznika odtwarza listę, więc metadane (z nowym układem) są pobierane ponownie. -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/spisy/metadane-listy"
            daneUrl="/api/v1/kpir/spisy"
            kluczPreferencji="kpir-spisy"
            linkWiersza="/kpir/spisy"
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
export class KpirSpisy {
  protected readonly odswiez = signal(0);
  protected readonly domyslneFiltry = { rok: String(new Date().getFullYear()) };
}

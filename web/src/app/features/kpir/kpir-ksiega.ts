import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';

/** Księga KPiR: lista zapisów (zaksięgowane wg Lp, potem bufor) budowana z metadanych wzoru; układ kolumn dostosowuje użytkownik. */
@Component({
  selector: 'mkp-kpir-ksiega',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Księga przychodów i rozchodów</h1></mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/kpir/zapis/nowy" i18n>Nowy zapis</a>
          <a mat-stroked-button routerLink="/kpir/bufor" i18n>Bufor</a>
          <a mat-stroked-button routerLink="/kpir/okresy" i18n>Okresy i podsumowania</a>
          <a mat-stroked-button routerLink="/kpir/autoksiegowanie" i18n>Auto-księgowanie</a>
          <a mat-stroked-button routerLink="/kpir/spisy" i18n>Spisy z natury</a>
          <a mat-stroked-button routerLink="/kpir/rok" i18n>Dochód roczny</a>
          <a mat-stroked-button routerLink="/kpir/jpk" i18n>JPK_PKPIR</a>
          <mkp-dostosuj-widok zasob="kpir.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        </div>
        <!-- Zmiana licznika odtwarza listę, więc metadane (z nowym układem) są pobierane ponownie. -->
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/kpir/metadane-listy"
            daneUrl="/api/v1/kpir/wpisy"
            kluczPreferencji="kpir"
            linkWiersza="/kpir/zapis"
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
export class KpirKsiega {
  protected readonly odswiez = signal(0);
  protected readonly domyslneFiltry = { rok: String(new Date().getFullYear()) };
}

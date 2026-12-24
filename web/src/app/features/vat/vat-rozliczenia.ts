import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicList } from '../../shared/ui/dynamic-list';
import { LimitZwolnieniaVat, komunikatLimitu } from './vat-modele';

/** Rozliczenia VAT roku z metadanych (układ `vat.rozliczenia.lista`) i stan limitu zwolnienia podmiotowego. */
@Component({
  selector: 'mkp-vat-rozliczenia',
  imports: [RouterLink, MatButtonModule, MatCardModule, DynamicList, DostosujWidok, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Rozliczenia VAT</h1></mat-card-header>
      <mat-card-content>
        <a mat-button routerLink="/vat/ewidencja" i18n>Ewidencja VAT</a>
        @if (limit(); as l) {
          @if (l.czynnyPodatnik !== true) {
            <section class="limit" aria-label="Limit zwolnienia z VAT" i18n-aria-label>
              <p [class.blad]="l.poziom === 'przekroczony' || l.poziom === 'alarm'" role="note">
                {{ komunikat(l) }}
              </p>
              <p>
                <ng-container i18n>Sprzedaż wliczana do limitu:</ng-container>
                {{ l.sprzedaz | kwota }} / {{ l.limit | kwota }}
                @if (l.proporcjonalny) {
                  <span i18n>(limit proporcjonalny do rozpoczęcia działalności)</span>
                }
              </p>
            </section>
          }
        }
        <mkp-dostosuj-widok
          zasob="vat.rozliczenia.lista"
          (zapisano)="odswiez.update((n) => n + 1)"
        />
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/vat/rozliczenia/metadane-listy"
            daneUrl="/api/v1/vat/rozliczenia"
            kluczPreferencji="vat-rozliczenia"
            linkWiersza="/vat/rozliczenia"
            kluczWiersza="okres"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .limit {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
      padding: 0 12px;
      margin: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class VatRozliczenia {
  private readonly http = inject(HttpClient);

  protected readonly odswiez = signal(0);
  protected readonly limit = signal<LimitZwolnieniaVat | null>(null);

  constructor() {
    void this.wczytajLimit();
  }

  protected komunikat(l: LimitZwolnieniaVat): string {
    return komunikatLimitu(l);
  }

  /** Limit jest dodatkiem do listy — jego błąd nie może jej zasłonić. */
  private async wczytajLimit(): Promise<void> {
    try {
      this.limit.set(
        await firstValueFrom(this.http.get<LimitZwolnieniaVat>('/api/v1/vat/limit-zwolnienia')),
      );
    } catch {
      this.limit.set(null);
    }
  }
}

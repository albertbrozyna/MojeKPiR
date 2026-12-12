import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { BiuroService, KlientBiura } from '../../core/biuro/biuro.service';
import { komunikatBledu } from './komunikat';

/** Dashboard biura: klienci z aktywnym powiązaniem i metryki z ich modułów (zbierane po stronie serwera osobno per firma). */
@Component({
  selector: 'mkp-biuro-klienci',
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Klienci biura</h1></mat-card-header>
      <mat-card-content>
        @if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
        <table>
          <caption class="sr-only" i18n>
            Klienci biura i ich metryki
          </caption>
          <thead>
            <tr>
              <th scope="col" i18n>Klient</th>
              <th scope="col" i18n>Terminy w krótce</th>
              <th scope="col" i18n>Najbliższy termin</th>
              <th scope="col" i18n>Ostatni import</th>
              <th scope="col" i18n>Powiadomienia</th>
              <th scope="col"><span class="sr-only" i18n>Akcje</span></th>
            </tr>
          </thead>
          <tbody>
            @for (k of klienci(); track k.tenantId) {
              <tr data-testid="klient">
                <th scope="row">{{ k.nazwa ?? k.tenantId }}</th>
                @if (k.maDostep && k.metryki) {
                  <td>{{ k.metryki.terminyWKrotce ?? '–' }}</td>
                  <td>
                    {{ k.metryki.najblizszyTerminTytul ?? '–' }} {{ k.metryki.najblizszyTermin }}
                  </td>
                  <td>
                    {{
                      k.metryki.ostatniImportO ? (k.metryki.ostatniImportO | date: 'short') : '–'
                    }}
                  </td>
                  <td>{{ k.metryki.nieprzeczytanePowiadomienia ?? '–' }}</td>
                } @else {
                  <td colspan="4" i18n>Brak przyznanego dostępu — ustaw go w macierzy.</td>
                }
                <td>
                  @if (k.maDostep) {
                    <button mat-button type="button" (click)="przelacz(k)" i18n>
                      Otwórz firmę
                    </button>
                  }
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="6" i18n>Brak klientów z aktywnym powiązaniem.</td>
              </tr>
            }
          </tbody>
        </table>
        <a mat-button [routerLink]="['/biuro', biuroId, 'powiazania']" i18n>Powiązania i dostęp</a>
        <a mat-button [routerLink]="['/biuro', biuroId, 'zespol']" i18n>Zespół i grupy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    ':host { display: block; } table { width: 100%; border-collapse: collapse; } th, td { text-align: left; padding: 6px; border-bottom: 1px solid var(--mat-sys-outline-variant); } .blad { color: var(--mat-sys-error); } .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }',
})
export class BiuroKlienci implements OnInit {
  private readonly api = inject(BiuroService);
  private readonly router = inject(Router);
  protected readonly biuroId = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  protected readonly klienci = signal<KlientBiura[]>([]);
  protected readonly blad = signal('');

  async ngOnInit(): Promise<void> {
    try {
      this.klienci.set(await this.api.klienci(this.biuroId));
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }

  protected async przelacz(k: KlientBiura): Promise<void> {
    this.blad.set('');
    try {
      await this.api.przelaczNaKlienta(this.biuroId, k.tenantId);
      await this.router.navigateByUrl('/');
    } catch (err) {
      this.blad.set(komunikatBledu(err));
    }
  }
}

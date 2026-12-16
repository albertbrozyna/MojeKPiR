import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { KpirService, PodsumowanieKpir } from '../../core/kpir/kpir.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

/** Podsumowanie miesiąca: sumy kolumn kwotowych wzoru za miesiąc i narastająco od początku roku (zapisy zaksięgowane). */
@Component({
  selector: 'mkp-kpir-podsumowanie',
  imports: [RouterLink, MatButtonModule, MatCardModule, KwotaPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Podsumowanie miesiąca</ng-container> {{ okres() }}
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (dane(); as p) {
          <p>
            <ng-container i18n>Zaksięgowanych zapisów w miesiącu:</ng-container>
            {{ p.liczbaZapisow }} ({{ p.wersjaWzoru }})
          </p>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Sumy kolumn"
            i18n-aria-label
          >
            <table>
              <caption class="sr-only" i18n>
                Sumy kolumn kwotowych
              </caption>
              <thead>
                <tr>
                  <th scope="col" i18n>Kolumna</th>
                  <th scope="col" class="liczba" i18n>Razem w miesiącu</th>
                  <th scope="col" class="liczba" i18n>Narastająco od początku roku</th>
                </tr>
              </thead>
              <tbody>
                @for (k of p.kolumny; track k.kod) {
                  <tr>
                    <td>{{ k.kolumna }}. {{ k.etykieta }}</td>
                    <td class="liczba">{{ k.miesiac | kwota }}</td>
                    <td class="liczba">{{ k.narastajaco | kwota }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        <a mat-button routerLink="/kpir/okresy" i18n>Wróć do okresów</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    td,
    th {
      padding: 4px 8px;
      text-align: left;
    }
    .liczba {
      text-align: right;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class KpirPodsumowanie {
  private readonly kpir = inject(KpirService);

  protected readonly okres = signal('');
  protected readonly dane = signal<PodsumowanieKpir | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((p) => void this.zaladuj(p.get('okres') ?? ''));
  }

  private async zaladuj(okres: string): Promise<void> {
    this.okres.set(okres);
    this.blad.set(null);
    try {
      this.dane.set(await this.kpir.podsumowanie(okres));
    } catch (err) {
      this.dane.set(null);
      this.blad.set(mapujProblem(err, []));
    }
  }
}

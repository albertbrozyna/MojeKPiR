import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import {
  MetadaneSrodkowTrwalych,
  NaliczenieAmortyzacji,
  SrodkiTrwaleService,
} from '../../core/srodki-trwale/srodki-trwale.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';

/**
 * Ewidencja środków trwałych i WNiP (art. 22n): lista z metadanych (`st.lista`) i naliczenie odpisów miesiąca
 * (`st.naliczenie`) — serwer księguje je zbiorczym wpisem KPiR w kolumnie wskazanej regułą.
 */
@Component({
  selector: 'mkp-srodki-trwale',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    DynamicList,
    DynamicForm,
    DostosujWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Środki trwałe i wartości niematerialne</h1>
      </mat-card-header>
      <mat-card-content>
        <div class="pasek">
          <a mat-flat-button routerLink="/srodki-trwale/nowy" i18n>Przyjmij środek</a>
          <a mat-stroked-button routerLink="/srodki-trwale/plan" i18n>Plan amortyzacji roku</a>
          <a mat-stroked-button routerLink="/srodki-trwale/jpk" i18n>JPK_ST</a>
          <mkp-dostosuj-widok zasob="st.lista" (zapisano)="odswiez.update((n) => n + 1)" />
        </div>
        @for (n of [odswiez()]; track n) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/srodki-trwale/metadane-listy"
            daneUrl="/api/v1/srodki-trwale"
            kluczPreferencji="srodki-trwale"
            linkWiersza="/srodki-trwale"
          />
        }
        <h2 i18n>Naliczenie odpisów amortyzacyjnych</h2>
        @if (automat() !== null) {
          <mat-checkbox
            #pole
            [checked]="automat() === true"
            [disabled]="trwa()"
            (change)="ustawAutomat($event.checked, pole)"
            i18n
            >Naliczaj co miesiąc automatycznie</mat-checkbox
          >
          <p class="opis" i18n>
            Program dodaje odpisy za poprzedni miesiąc do bufora księgi i powiadamia Cię o tym.
            Zapis nadal księgujesz samodzielnie.
          </p>
        }
        @if (meta(); as m) {
          <div class="pasek">
            <mkp-dostosuj-widok zasob="st.naliczenie" (zapisano)="zaladuj()" />
          </div>
          <mkp-dynamic-form
            [pola]="m.polaNaliczenia"
            [uklad]="m.ukladNaliczenia?.uklad ?? null"
            [wartosci]="domyslneNaliczenie"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Nalicz i zaksięguj"
            i18n-etykieta
            (zapisz)="nalicz($event)"
          />
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (wynik(); as w) {
          <section role="status" aria-live="polite">
            <p>
              <ng-container i18n>Naliczono za</ng-container> {{ w.miesiac }}/{{ w.rok }}:
              {{ w.suma }}
              @if (w.wpisKpirId) {
                · <a [routerLink]="['/kpir/zapis', w.wpisKpirId]" i18n>wpis w KPiR</a>
              }
            </p>
            @if (w.odpisy.length > 0) {
              <ul>
                @for (o of w.odpisy; track o.id) {
                  <li>
                    {{ o.numerInwentarzowy }} {{ o.nazwa }}: {{ o.kwota }}
                    @if (o.kosztPodatkowy && o.kosztPodatkowy !== o.kwota) {
                      (<ng-container i18n>koszt podatkowy</ng-container> {{ o.kosztPodatkowy }})
                    }
                  </li>
                }
              </ul>
            }
            @if (w.ostrzezenia?.length) {
              <p i18n>Sprawdź:</p>
              <ul class="blad">
                @for (o of w.ostrzezenia; track o.id) {
                  <li>{{ o.numerInwentarzowy }} {{ o.nazwa }}: {{ o.komunikat }}</li>
                }
              </ul>
            }
            @if (w.pominiete.length > 0) {
              <p i18n>Pominięte:</p>
              <ul class="blad">
                @for (o of w.pominiete; track o.id) {
                  <li>{{ o.numerInwentarzowy }} {{ o.nazwa }}: {{ o.komunikat }}</li>
                }
              </ul>
            }
          </section>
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
    .opis {
      margin: 0 0 12px;
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class SrodkiTrwale implements OnInit {
  private readonly api = inject(SrodkiTrwaleService);
  protected readonly odswiez = signal(0);
  protected readonly meta = signal<MetadaneSrodkowTrwalych | null>(null);
  protected readonly wynik = signal<NaliczenieAmortyzacji | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  /** `null` = jeszcze niewczytany. */
  protected readonly automat = signal<boolean | null>(null);
  protected readonly domyslneNaliczenie = poprzedniMiesiac(new Date());

  async ngOnInit(): Promise<void> {
    await Promise.all([this.zaladuj(), this.zaladujAutomat()]);
  }

  private async zaladujAutomat(): Promise<void> {
    try {
      this.automat.set((await this.api.automat()).wlaczony);
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async ustawAutomat(wlaczony: boolean, pole: { checked: boolean }): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      this.automat.set((await this.api.ustawAutomat(wlaczony)).wlaczony);
    } catch (err) {
      // Pole przestawiło się już samo, a serwer odmówił.
      pole.checked = !wlaczony;
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async zaladuj(): Promise<void> {
    try {
      this.meta.set(await this.api.metadane());
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async nalicz(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      this.wynik.set(
        await this.api.naliczOdpisy(
          Number(dane['rok']),
          Number(dane['miesiac']),
          crypto.randomUUID(),
        ),
      );
      this.odswiez.update((n) => n + 1);
    } catch (err) {
      this.blad.set(mapujProblem(err, ['rok', 'miesiac']));
    } finally {
      this.trwa.set(false);
    }
  }
}

/** Domyślnie miesiąc poprzedni — odpisy nalicza się po zakończeniu miesiąca. */
export function poprzedniMiesiac(dzis: Date): { rok: string; miesiac: string } {
  const m = dzis.getMonth();
  return m === 0
    ? { rok: String(dzis.getFullYear() - 1), miesiac: '12' }
    : { rok: String(dzis.getFullYear()), miesiac: String(m) };
}

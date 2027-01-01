import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { MetadaneFormularzaPit } from '../pit/pit-modele';

const URL = '/api/v1/symulacje/zakup';

export interface RokZakupu {
  rok: number;
  zaplata: string;
  vatOdliczony: string;
  koszt: string;
  mniejPodatku: string;
  mniejZdrowotnej: string;
}

export interface WariantZakupu {
  finansowanie: string;
  finansowanieNazwa: string;
  metoda: string | null;
  metodaNazwa: string | null;
  zaplata: string;
  vatOdliczony: string;
  koszt: string;
  mniejPodatku: string;
  mniejZdrowotnej: string;
  kosztPoPodatkach: string;
  lata: RokZakupu[];
  uwagi: string[];
}

export interface SymulacjaZakupu {
  lata: number;
  formaNazwa: string;
  przychod: string;
  koszty: string;
  cenaBrutto: string;
  stawkaAmortyzacji: string;
  warianty: WariantZakupu[];
  pominiete: { finansowanie: string; metoda: string | null; powod: string }[];
  ostrzezenia: string[];
  zalozenia: string[];
  zastrzezenie: string;
}

interface Metadane extends MetadaneFormularzaPit {
  dzis: string;
  odliczamVat: boolean | null;
}

/** Symulator zakupu (etap 21, ADR-110): gotówka, kredyt i leasing z metodami amortyzacji; układ `symulacje.zakup`. Niczego nie zapisuje. */
@Component({
  selector: 'mkp-symulator-zakupu',
  imports: [MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Symulator zakupu</h1></mat-card-header>
      <mat-card-content>
        <p i18n>
          Porównaj, ile naprawdę kosztuje zakup po odliczeniu VAT, podatku i składki zdrowotnej.
          Kredyt i leasing policzymy, gdy podasz liczbę rat.
        </p>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.bledyOgolne.join(' ') || b.komunikat }}</p>
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="symulacje.zakup" (zapisano)="wczytajMetadane()" />
          <mkp-dynamic-form
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="blad()"
            [trwa]="trwa()"
            etykieta="Porównaj"
            i18n-etykieta
            (zapisz)="porownaj($event)"
          />
        }
        @if (wynik(); as w) {
          <h2 i18n>Wynik po {{ w.lata }} latach</h2>
          <p>
            <ng-container i18n>Cena brutto:</ng-container> {{ w.cenaBrutto }},
            <ng-container i18n>forma:</ng-container> {{ w.formaNazwa }},
            <ng-container i18n>roczny przychód:</ng-container> {{ w.przychod }},
            <ng-container i18n>roczne koszty:</ng-container> {{ w.koszty }},
            <ng-container i18n>stawka amortyzacji:</ng-container> {{ w.stawkaAmortyzacji }}%
          </p>
          @for (o of w.ostrzezenia; track o) {
            <p role="note">{{ o }}</p>
          }
          <div class="przewijanie" tabindex="0" role="region" aria-label="Wyniki" i18n-aria-label>
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Sposób</th>
                  <th scope="col" i18n>Zapłacisz</th>
                  <th scope="col" i18n>VAT do odliczenia</th>
                  <th scope="col" i18n>Koszt podatkowy</th>
                  <th scope="col" i18n>Mniej podatku</th>
                  <th scope="col" i18n>Mniej składki zdrowotnej</th>
                  <th scope="col" i18n>Koszt po podatkach</th>
                </tr>
              </thead>
              <tbody>
                @for (v of w.warianty; track $index; let pierwszy = $first) {
                  <tr>
                    <th scope="row">
                      {{ nazwa(v) }}
                      @if (pierwszy && w.warianty.length > 1) {
                        <small i18n>najtaniej</small>
                      }
                    </th>
                    <td>{{ v.zaplata }}</td>
                    <td>{{ v.vatOdliczony }}</td>
                    <td>{{ v.koszt }}</td>
                    <td>{{ v.mniejPodatku }}</td>
                    <td>{{ v.mniejZdrowotnej }}</td>
                    <td>{{ v.kosztPoPodatkach }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <h3 i18n>Rok po roku</h3>
          @for (v of w.warianty; track $index) {
            <details>
              <summary>{{ nazwa(v) }}</summary>
              @for (u of v.uwagi; track u) {
                <p role="note">{{ u }}</p>
              }
              <div class="przewijanie" tabindex="0" role="region" [attr.aria-label]="nazwa(v)">
                <table>
                  <thead>
                    <tr>
                      <th scope="col" i18n>Rok</th>
                      <th scope="col" i18n>Zapłacisz</th>
                      <th scope="col" i18n>VAT do odliczenia</th>
                      <th scope="col" i18n>Koszt podatkowy</th>
                      <th scope="col" i18n>Mniej podatku</th>
                      <th scope="col" i18n>Mniej składki zdrowotnej</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (r of v.lata; track r.rok) {
                      <tr>
                        <th scope="row">{{ r.rok }}</th>
                        <td>{{ r.zaplata }}</td>
                        <td>{{ r.vatOdliczony }}</td>
                        <td>{{ r.koszt }}</td>
                        <td>{{ r.mniejPodatku }}</td>
                        <td>{{ r.mniejZdrowotnej }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            </details>
          }
          @if (w.pominiete.length > 0) {
            <h3 i18n>Nie policzono</h3>
            <ul>
              @for (p of w.pominiete; track $index) {
                <li>
                  {{ p.finansowanie
                  }}<ng-container>{{ p.metoda ? ', ' + p.metoda : '' }}</ng-container
                  >: {{ p.powod }}
                </li>
              }
            </ul>
          }
          <h3 i18n>Założenia</h3>
          <ul>
            @for (z of w.zalozenia; track z) {
              <li>{{ z }}</li>
            }
          </ul>
          <p>
            <strong>{{ w.zastrzezenie }}</strong>
          </p>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .blad {
      color: var(--mat-sys-error);
    }
    .przewijanie {
      overflow-x: auto;
    }
    table {
      border-collapse: collapse;
    }
    th,
    td {
      padding: 4px 12px;
      text-align: right;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    th:first-child {
      text-align: left;
    }
    small {
      display: block;
    }
    details {
      margin: 8px 0;
    }
  `,
})
export class SymulatorZakupu {
  private readonly http = inject(HttpClient);

  protected readonly meta = signal<Metadane | null>(null);
  protected readonly wartosci = signal<Record<string, unknown>>({});
  protected readonly wynik = signal<SymulacjaZakupu | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);

  constructor() {
    void this.wczytajMetadane();
  }

  protected nazwa(v: WariantZakupu): string {
    return v.metodaNazwa ? `${v.finansowanieNazwa}, ${v.metodaNazwa}` : v.finansowanieNazwa;
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      const m = await firstValueFrom(this.http.get<Metadane>(`${URL}/metadane-formularza`));
      if (this.meta() === null) {
        this.wartosci.set({
          data: m.dzis,
          stawkaVat: '23',
          lata: 5,
          odliczamVat: m.odliczamVat ?? false,
        });
      }
      this.meta.set(m);
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    }
  }

  protected async porownaj(wartosci: Record<string, unknown>): Promise<void> {
    this.wynik.set(null);
    this.blad.set(null);
    this.trwa.set(true);
    try {
      this.wynik.set(await firstValueFrom(this.http.post<SymulacjaZakupu>(URL, wartosci)));
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}

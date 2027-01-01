import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { etykietaStawki } from '../faktury/faktura-formularz';
import { MetadaneFormularzaVat, ZapisVat, komunikatOczekiwania } from './vat-modele';

const URL = '/api/v1/vat/zapisy';

/** Zapis ewidencji VAT: kwoty wg stawek i decyzja o okresie ujęcia (formularz `vat.zapis.ujecie`), dopóki okres nie jest rozliczony. */
@Component({
  selector: 'mkp-vat-zapis',
  imports: [RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title><ng-container i18n>Zapis VAT</ng-container> {{ zapis()?.numer }}</h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (zapis(); as z) {
          <p>
            @if (z.dokumentTyp === 'korekta-pojazd') {
              <ng-container i18n>Korekta VAT od zakupu samochodu</ng-container>
            } @else {
              <a [routerLink]="[z.rejestr === 'Zakup' ? '/zakupy' : '/faktury', z.dokumentId]" i18n
                >Dokument źródłowy</a
              >
            }
            — {{ z.kontrahent?.nazwa ?? '' }} {{ z.kontrahent?.nip ?? '' }}, {{ z.dataWystawienia }}
          </p>
          @if (z.powodOczekiwania; as p) {
            <p role="note">{{ oczekiwanie(p) }}</p>
          } @else {
            <p>
              <ng-container i18n>Ujęty w miesiącu:</ng-container> {{ z.miesiac }} ({{ z.dataVat }})
            </p>
          }
          @if (z.uzasadnienie; as u) {
            <p><ng-container i18n>Uzasadnienie:</ng-container> {{ u }}</p>
          }
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Kwoty wg stawek"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Stawka</th>
                  <th scope="col" i18n>Netto</th>
                  <th scope="col" i18n>VAT</th>
                  @if (z.rejestr === 'Zakup') {
                    <th scope="col" i18n>Do odliczenia</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (s of z.stawki; track $index) {
                  <tr>
                    <td>
                      {{ stawka(s.stawka) }}
                      @if (s.srodkiTrwale) {
                        <ng-container i18n>(środki trwałe)</ng-container>
                      }
                    </td>
                    <td class="kwota">{{ s.netto }}</td>
                    <td class="kwota">{{ s.vat }}</td>
                    @if (z.rejestr === 'Zakup') {
                      <td class="kwota">{{ s.odliczenie }}</td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (akcja(); as a) {
            @if (a.enabled) {
              @if (meta(); as m) {
                <h2>{{ a.label }}</h2>
                <mkp-dostosuj-widok zasob="vat.zapis.ujecie" (zapisano)="wczytajMetadane()" />
                <mkp-dynamic-form
                  [pola]="m.pola"
                  [uklad]="m.uklad?.uklad ?? null"
                  [wartosci]="wartosci()"
                  [bledySerwera]="blad()"
                  [trwa]="trwa()"
                  (zapisz)="ujmij($event)"
                />
              }
            } @else if (a.disabledReason) {
              <p role="note">{{ a.disabledReason }}</p>
            }
          }
        }
        @if (akcjaOznaczen(); as a) {
          @if (metaOznaczen(); as m) {
            @if (m.pola.length > 0) {
              <h2>{{ a.label }}</h2>
              <mkp-dostosuj-widok
                zasob="vat.zapis.oznaczenia"
                (zapisano)="wczytajMetadaneOznaczen()"
              />
              <mkp-dynamic-form
                [pola]="m.pola"
                [uklad]="m.uklad?.uklad ?? null"
                [wartosci]="wartosciOznaczen()"
                [bledySerwera]="bladOznaczen()"
                [trwa]="trwa()"
                (zapisz)="oznacz($event)"
              />
            }
          }
        }
        <a mat-button routerLink="/vat/ewidencja" i18n>Wróć do ewidencji</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .przewijana {
      overflow-x: auto;
    }
    th,
    td {
      padding: 4px 12px;
      text-align: left;
    }
    .kwota {
      text-align: right;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class VatZapis {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);

  protected readonly zapis = signal<ZapisVat | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly meta = signal<MetadaneFormularzaVat | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly akcja = computed(() => this.akcje().find((a) => a.id === 'ujmij') ?? null);
  protected readonly metaOznaczen = signal<MetadaneFormularzaVat | null>(null);
  protected readonly bladOznaczen = signal<BladZSerwera | null>(null);
  protected readonly akcjaOznaczen = computed(
    () => this.akcje().find((a) => a.id === 'oznacz' && a.enabled) ?? null,
  );
  protected readonly wartosciOznaczen = computed<Record<string, unknown>>(() => ({
    ...this.zapis()?.oznaczenia,
  }));
  protected readonly wartosci = computed(() => {
    const z = this.zapis();
    return z?.status === 'Ujety'
      ? {
          data: z.dataVat,
          miesiac: z.rejestr === 'Zakup' ? z.miesiac : null,
          uzasadnienie: z.uzasadnienie,
        }
      : {};
  });
  private id = '';

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((p) => {
      this.id = p.get('id') ?? '';
      void this.wczytaj();
    });
  }

  protected stawka(s: string): string {
    return etykietaStawki(s);
  }

  protected oczekiwanie(powod: string): string {
    return komunikatOczekiwania(powod);
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(this.http.get<MetadaneFormularzaVat>(`${URL}/metadane-formularza`)),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    }
  }

  protected async wczytajMetadaneOznaczen(): Promise<void> {
    try {
      this.metaOznaczen.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaVat>(`${URL}/${this.id}/oznaczenia/metadane`),
        ),
      );
    } catch (e) {
      this.bladOznaczen.set(mapujProblem(e, []));
    }
  }

  protected async oznacz(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.bladOznaczen.set(null);
    this.komunikat.set(null);
    try {
      await firstValueFrom(this.http.put(`${URL}/${this.id}/oznaczenia`, dane));
      await this.wczytaj();
      this.komunikat.set($localize`Zapisano oznaczenia JPK.`);
    } catch (e) {
      this.bladOznaczen.set(mapujProblem(e, this.metaOznaczen()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async ujmij(dane: Record<string, unknown>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await firstValueFrom(this.http.post(`${URL}/${this.id}/ujecie`, dane));
      await this.wczytaj();
      this.komunikat.set($localize`Zapisano okres ujęcia.`);
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }

  private async wczytaj(): Promise<void> {
    try {
      const o = await firstValueFrom(
        this.http.get<OdpowiedzZAkcjami<ZapisVat>>(`${URL}/${this.id}`),
      );
      this.zapis.set(o.data);
      this.akcje.set(o._actions);
      if (!this.meta()) {
        await this.wczytajMetadane();
      }
      if (this.akcjaOznaczen()) {
        await this.wczytajMetadaneOznaczen();
      }
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    }
  }
}

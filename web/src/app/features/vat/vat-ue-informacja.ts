import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { nazwaZNaglowka } from '../../core/kpir/jpk.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  InformacjaVatUe,
  MetadaneFormularzaVat,
  etykietaSekcjiVatUe,
  etykietaStatusuRozliczenia,
  komunikatOstrzezeniaVat,
} from './vat-modele';

const URL_UE = '/api/v1/vat/ue';

/** Informacja VAT-UE miesiąca: pozycje z ewidencji, zatwierdzenie, korekta i plik XML (układ `vat.ue`). */
@Component({
  selector: 'mkp-vat-ue-informacja',
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Informacja VAT-UE</ng-container> {{ informacja()?.miesiac }}
          @if (informacja(); as i) {
            <span class="status">{{ status(i.status) }}</span>
          }
        </h1>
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
        @if (informacja(); as i) {
          @for (o of i.ostrzezenia; track o) {
            <p role="note">{{ ostrzezenie(o) }}</p>
          }
          @if (i.bezNumeru.length > 0) {
            <p>
              <ng-container i18n>Dokumenty bez właściwego numeru VAT-UE kontrahenta:</ng-container>
              {{ i.bezNumeru.join(', ') }}
            </p>
          }
          @if (i.niepotwierdzoneVies.length > 0) {
            <p>
              <ng-container i18n>Numery niepotwierdzone w VIES:</ng-container>
              {{ i.niepotwierdzoneVies.join(', ') }}
            </p>
          }
          @if (i.pozycje.length > 0) {
            <div
              class="przewijana"
              role="region"
              tabindex="0"
              aria-label="Pozycje informacji"
              i18n-aria-label
            >
              <table>
                <thead>
                  <tr>
                    <th scope="col" i18n>Rodzaj transakcji</th>
                    <th scope="col" i18n>Kraj</th>
                    <th scope="col" i18n>Numer VAT-UE</th>
                    <th scope="col" i18n>Wartość (PLN)</th>
                  </tr>
                </thead>
                <tbody>
                  @for (p of i.pozycje; track p.sekcja + p.kraj + p.numer) {
                    <tr>
                      <td>{{ sekcja(p.sekcja) }}</td>
                      <td>{{ p.kraj }}</td>
                      <td>{{ p.numer }}</td>
                      <td class="kwota">{{ p.kwota }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          } @else {
            <p i18n>W tym miesiącu nie ma transakcji do wykazania.</p>
          }
          @if (i.zmiany.length > 0) {
            <h2 i18n>Zmiany od zatwierdzonej wersji</h2>
            <ul>
              @for (z of i.zmiany; track $index) {
                <li>
                  {{ sekcja((z.bylo ?? z.jest)!.sekcja) }}, {{ (z.bylo ?? z.jest)!.kraj
                  }}{{ (z.bylo ?? z.jest)!.numer }}: <ng-container i18n>było</ng-container>
                  {{ z.bylo?.kwota ?? '—' }}, <ng-container i18n>jest</ng-container>
                  {{ z.jest?.kwota ?? '—' }}
                </li>
              }
            </ul>
          }
          @if (meta(); as m) {
            <mkp-dostosuj-widok zasob="vat.ue" (zapisano)="wczytajMetadane()" />
            <mkp-dynamic-form
              #formularz
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="i"
              [bledySerwera]="blad()"
              [tylkoPola]="true"
            />
            @if (edytowalne() && i.status !== 'Zatwierdzone') {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="zatwierdz()">
                @if (i.wersja > 0) {
                  <ng-container i18n>Zatwierdź korektę</ng-container>
                } @else {
                  <ng-container i18n>Zatwierdź informację</ng-container>
                }
              </button>
            }
          }
          @if (i.wersje.length > 0) {
            <h2 i18n>Zatwierdzone wersje</h2>
            <p i18n>
              Program nie wysyła informacji do urzędu. Pobierz plik i złóż go przez system
              e-Deklaracje albo przepisz dane do formularza na podatki.gov.pl.
            </p>
            <ul>
              @for (w of i.wersje; track w.wersja) {
                <li>
                  {{ w.formularz }} ({{ w.wersja }}) —
                  {{ w.zatwierdzonoO | date: 'yyyy-MM-dd HH:mm' }}; {{ w.razem }} PLN
                  {{ w.uzasadnienie ?? '' }}
                  <button
                    mat-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="pobierz(w.wersja)"
                    i18n
                  >
                    Pobierz XML
                  </button>
                </li>
              }
            </ul>
          }
        }
        <a mat-button routerLink="/vat/ue" i18n>Wróć do listy</a>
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
    .status {
      margin-left: 12px;
      font: var(--mat-sys-body-medium);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class VatUeInformacja {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  protected readonly informacja = signal<InformacjaVatUe | null>(null);
  protected readonly meta = signal<MetadaneFormularzaVat | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  protected readonly sekcja = etykietaSekcjiVatUe;
  protected readonly status = etykietaStatusuRozliczenia;
  protected readonly ostrzezenie = komunikatOstrzezeniaVat;
  private miesiac = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.miesiac = p.get('miesiac') ?? '';
        void this.wykonaj(async () => {
          this.informacja.set(
            await firstValueFrom(this.http.get<InformacjaVatUe>(`${URL_UE}/${this.miesiac}`)),
          );
          await this.wczytajMetadane();
        });
      });
  }

  protected async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(this.http.get<MetadaneFormularzaVat>(`${URL_UE}/metadane-formularza`)),
    );
  }

  /** Razem z decyzją idzie suma, którą użytkownik widział — zmiana ewidencji w międzyczasie kończy się konfliktem. */
  protected async zatwierdz(): Promise<void> {
    const w = this.formularz()?.zbierz() as Record<string, unknown> | null | undefined;
    if (
      !w ||
      !(await this.potwierdzenie.zapytaj(
        $localize`Zatwierdzić informację VAT-UE? Późniejsze zmiany będą możliwe tylko korektą.`,
      ))
    ) {
      return;
    }
    await this.wykonaj(async () => {
      this.informacja.set(
        await firstValueFrom(
          this.http.post<InformacjaVatUe>(`${URL_UE}/${this.miesiac}/zatwierdz`, {
            uzasadnienie: w['uzasadnienie'] ?? null,
            razem: this.informacja()?.razem ?? null,
          }),
        ),
      );
      this.komunikat.set($localize`Informacja zatwierdzona — pobierz plik i złóż go w urzędzie.`);
    });
  }

  protected async pobierz(wersja: number): Promise<void> {
    await this.wykonaj(async () => {
      const odp = await firstValueFrom(
        this.http.get(`${URL_UE}/${this.miesiac}/plik`, {
          params: { wersja },
          observe: 'response',
          responseType: 'blob',
        }),
      );
      this.zapiszPlik(
        odp.body as Blob,
        nazwaZNaglowka(odp.headers.get('Content-Disposition'), `VAT-UE_${this.miesiac}.xml`),
      );
    });
  }

  /** Pobranie pliku przez tymczasowy odnośnik (wydzielone, by testy mogły je podmienić). */
  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}

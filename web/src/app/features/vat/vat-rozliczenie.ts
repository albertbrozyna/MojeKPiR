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
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { etykietaStawki } from '../faktury/faktura-formularz';
import {
  MetadaneFormularzaVat,
  RozliczenieVat,
  etykietaStatusuRozliczenia,
  komunikatOstrzezeniaVat,
} from './vat-modele';

const URL = '/api/v1/vat/rozliczenia';

/** Rozliczenie VAT okresu: podgląd liczony na serwerze, decyzja o zwrocie, zatwierdzenie i korekty (układ `vat.rozliczenie`). */
@Component({
  selector: 'mkp-vat-rozliczenie',
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule, DostosujWidok, DynamicForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Rozliczenie VAT</ng-container> {{ rozliczenie()?.nazwa }}
          @if (rozliczenie(); as r) {
            <span class="status">{{ status(r.status) }}</span>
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
        @if (rozliczenie(); as r) {
          @for (o of r.ostrzezenia; track o) {
            <p role="note">{{ ostrzezenie(o) }}</p>
          }
          <p>
            <ng-container i18n>Zapisów w ewidencji:</ng-container> {{ r.liczbaZapisow }},
            <ng-container i18n>oczekujących:</ng-container> {{ r.liczbaOczekujacych }}
            <a mat-button routerLink="/vat/ewidencja" i18n>Ewidencja VAT</a>
            <a mat-button routerLink="/vat/wplaty" i18n>Wpłaty VAT</a>
            @if (doZaplaty(r)) {
              <a
                mat-button
                routerLink="/vat/wplaty"
                [queryParams]="{ okres: r.nazwa, kwota: r.pozostaloDoZaplaty }"
                i18n
                >Wpisz wpłatę za ten okres</a
              >
            }
          </p>
          @if (r.stawki.length > 0) {
            <div
              class="przewijana"
              role="region"
              tabindex="0"
              aria-label="Podatek należny wg stawek"
              i18n-aria-label
            >
              <table>
                <thead>
                  <tr>
                    <th scope="col" i18n>Stawka</th>
                    <th scope="col" i18n>Podstawa</th>
                    <th scope="col" i18n>Podatek należny</th>
                  </tr>
                </thead>
                <tbody>
                  @for (s of r.stawki; track s.stawka) {
                    <tr>
                      <td>{{ stawka(s.stawka) }}</td>
                      <td class="kwota">{{ s.podstawa }}</td>
                      <td class="kwota">{{ s.podatek }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
          @if (r.zakupy; as z) {
            <p>
              <ng-container i18n>Podatek naliczony — środki trwałe:</ng-container>
              {{ z.vatSrodkiTrwale }}
              (<ng-container i18n>netto</ng-container> {{ z.nettoSrodkiTrwale }}),
              <ng-container i18n>pozostałe nabycia:</ng-container>
              {{ z.vatPozostale }} (<ng-container i18n>netto</ng-container> {{ z.nettoPozostale }})
            </p>
            @if (korekty(z); as k) {
              <p>
                <ng-container i18n>Korekty podatku odliczonego wcześniej:</ng-container> {{ k }}
              </p>
            }
          }
          @if (meta(); as m) {
            <mkp-dostosuj-widok zasob="vat.rozliczenie" (zapisano)="wczytajMetadane()" />
            <mkp-dynamic-form
              #formularz
              [pola]="m.pola"
              [uklad]="m.uklad?.uklad ?? null"
              [wartosci]="r"
              [bledySerwera]="blad()"
              [tylkoPola]="true"
            />
            @if (edytowalne()) {
              <div class="pasek">
                <button
                  mat-stroked-button
                  type="button"
                  [disabled]="trwa()"
                  (click)="przelicz()"
                  i18n
                >
                  Przelicz
                </button>
                <button mat-flat-button type="button" [disabled]="trwa()" (click)="zatwierdz()">
                  @if (r.wersja > 0) {
                    <ng-container i18n>Zatwierdź korektę</ng-container>
                  } @else {
                    <ng-container i18n>Zatwierdź rozliczenie</ng-container>
                  }
                </button>
              </div>
            }
          }
          @if (r.wersje.length > 0) {
            <h2 i18n>Historia rozliczenia</h2>
            <ul>
              @for (w of r.wersje; track w.wersja) {
                <li>
                  <ng-container i18n>Wersja</ng-container> {{ w.wersja }} —
                  {{ w.zatwierdzonoO | date: 'yyyy-MM-dd HH:mm' }};
                  <ng-container i18n>do wpłaty:</ng-container> {{ w.doWplaty }},
                  <ng-container i18n>do zwrotu:</ng-container> {{ w.doZwrotu }},
                  <ng-container i18n>do przeniesienia:</ng-container> {{ w.doPrzeniesienia }}
                  {{ w.uzasadnienie ?? '' }}
                </li>
              }
            </ul>
          }
        }
        <a mat-button routerLink="/vat/rozliczenia" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      margin: 8px 0;
    }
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
export class VatRozliczenieEkran {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly formularz = viewChild<DynamicForm>('formularz');

  protected readonly rozliczenie = signal<RozliczenieVat | null>(null);
  protected readonly meta = signal<MetadaneFormularzaVat | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly edytowalne = computed(
    () => this.meta()?.pola.some((p) => p.editable) ?? false,
  );
  private okres = '';

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((p) => {
      this.okres = p.get('okres') ?? '';
      void this.wczytaj();
    });
  }

  /** Kwoty korekt środków trwałych i pozostałych nabyć; zero nie jest pokazywane. */
  protected korekty(z: NonNullable<RozliczenieVat['zakupy']>): string | null {
    const kwoty = [z.korektaSrodkiTrwale, z.korektaPozostale].filter((k) => Number(k ?? 0) !== 0);
    return kwoty.join(', ') || null;
  }

  /** Wpłatę za okres proponujemy dopiero po zatwierdzeniu — wcześniej kwota może się zmienić. */
  protected doZaplaty(r: RozliczenieVat): boolean {
    return r.wersja > 0 && Number(r.pozostaloDoZaplaty ?? 0) > 0;
  }

  protected stawka(s: string): string {
    return etykietaStawki(s);
  }

  protected status(s: string): string {
    return etykietaStatusuRozliczenia(s);
  }

  protected ostrzezenie(kod: string): string {
    return komunikatOstrzezeniaVat(kod);
  }

  protected async wczytajMetadane(): Promise<void> {
    try {
      this.meta.set(
        await firstValueFrom(
          this.http.get<MetadaneFormularzaVat>(`${URL}/metadane-formularza`, {
            params: { okres: this.okres },
          }),
        ),
      );
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    }
  }

  protected przelicz(): Promise<void> {
    return this.wyslij('przelicz');
  }

  protected async zatwierdz(): Promise<void> {
    const zgoda = await this.potwierdzenie.zapytaj(
      $localize`Zatwierdzić rozliczenie? Zapisy okresu staną się niezmienne, a poprawki będą możliwe tylko korektą.`,
    );
    if (zgoda) {
      await this.wyslij('zatwierdz');
    }
  }

  /** Wysyła decyzje z formularza; przy zatwierdzaniu także liczbę zapisów, którą użytkownik widział. */
  private async wyslij(operacja: 'przelicz' | 'zatwierdz'): Promise<void> {
    const f = this.formularz();
    if (!f) {
      return;
    }
    const w = f.zbierz() as Record<string, unknown> | null;
    if (!w) {
      return;
    }
    const zatwierdzenie = operacja === 'zatwierdz';
    const dane = {
      zPrzeniesienia: w['zPrzeniesienia'] ?? null,
      doZwrotu: w['doZwrotu'] ?? null,
      terminZwrotu: w['terminZwrotu'] ?? null,
      uzasadnienie: w['uzasadnienie'] ?? null,
      liczbaZapisow: zatwierdzenie ? this.rozliczenie()?.liczbaZapisow : null,
    };
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      const r = await firstValueFrom(
        this.http.post<RozliczenieVat>(`${URL}/${this.okres}/${operacja}`, dane),
      );
      this.rozliczenie.set(r);
      if (zatwierdzenie) {
        this.komunikat.set($localize`Rozliczenie zatwierdzone.`);
        await this.wczytajMetadane();
      }
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }

  private async wczytaj(): Promise<void> {
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      this.rozliczenie.set(
        await firstValueFrom(this.http.get<RozliczenieVat>(`${URL}/${this.okres}`)),
      );
      await this.wczytajMetadane();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    }
  }
}

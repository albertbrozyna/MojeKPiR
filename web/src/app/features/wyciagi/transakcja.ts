import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { ActionBar } from '../../shared/ui/action-bar';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Rozrachunek, URL_ROZRACHUNKI } from '../rozrachunki/rozrachunki-modele';
import {
  MetadaneParowania,
  Propozycja,
  TransakcjaParowania,
  URL_PAROWANIE,
  URL_TRANSAKCJE,
  procent,
} from './parowanie-modele';

/** Jeden przelew z wyciągu: propozycje z powodami, dopasowanie ręczne (układ `wyciagi.dopasowanie`), pominięcie i cofnięcie. */
@Component({
  selector: 'mkp-transakcja-bankowa',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    DataPipe,
    KwotaPipe,
    ActionBar,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Przelew z wyciągu</h1></mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (dane(); as d) {
          @let t = d.transakcja;
          <p>
            <strong>{{ t.kwota | kwota: t.waluta }}</strong>, {{ t.dataKsiegowania | data }},
            {{ t.kontrahentNazwa ?? '—' }}
            {{ t.kontrahentIbanMaskowany }}
          </p>
          <p>{{ t.tytul }}</p>
          @if (t.powodPominiecia) {
            <p><ng-container i18n>Pominięto. Powód:</ng-container> {{ t.powodPominiecia }}</p>
          }
          @if (d.dopasowanie; as m) {
            <section aria-labelledby="dopasowanie">
              <h2 id="dopasowanie" i18n>Dopasowanie</h2>
              <p>
                {{ m.celNazwa }}
                @if (m.okres) {
                  , {{ m.okres }}
                }
                @if (m.pewnosc) {
                  , <ng-container i18n>pewność</ng-container> {{ procent(m.pewnosc) }}
                }
                @if (m.sposob === 'Automatyczne') {
                  , <ng-container i18n>dopasowane automatycznie</ng-container>
                }
              </p>
              @if (m.zapisId && (m.cel === 'rozrachunki' || m.cel === 'platnosc')) {
                <a mat-button [routerLink]="['/platnosci', m.zapisId]" i18n>Pokaż płatność</a>
              }
            </section>
          }
          <mkp-action-bar [akcje]="pasek()" (wykonano)="odswiez()" (blad)="blad.set($event)" />

          @if (moznaDopasowac()) {
            <section aria-labelledby="propozycje">
              <h2 id="propozycje" i18n>Propozycje</h2>
              <ul class="propozycje">
                @for (p of propozycje(); track p.klucz) {
                  <li>
                    <div>
                      <strong>{{ p.celNazwa }}</strong>
                      @if (p.okres) {
                        , {{ p.okres }}
                      }
                      , <ng-container i18n>pewność</ng-container> {{ procent(p.pewnosc) }}
                      @if (!p.pewna) {
                        <span i18n>(sprawdź przed przyjęciem)</span>
                      }
                    </div>
                    @for (r of p.rozrachunki; track r.id) {
                      <div>
                        {{ r.numer }}, {{ r.kontrahentNazwa ?? '—' }}:
                        {{ r.kwota | kwota: t.waluta }}
                        <ng-container i18n>z</ng-container> {{ r.saldo | kwota: t.waluta }}
                      </div>
                    }
                    <div class="powody">
                      @for (u of p.uzasadnienia; track u.kod; let ostatni = $last) {
                        {{ u.opis }}{{ u.wartosc ? ': ' + (u.wartosc | data) : ''
                        }}{{ ostatni ? '' : ' · ' }}
                      }
                    </div>
                    <button
                      mat-stroked-button
                      type="button"
                      [disabled]="trwa()"
                      [attr.aria-label]="opisPrzyjecia(p)"
                      (click)="przyjmij(p)"
                      i18n
                    >
                      Przyjmij
                    </button>
                  </li>
                } @empty {
                  <li i18n>Nic nie pasuje. Dopasuj przelew ręcznie albo go pomiń.</li>
                }
              </ul>
            </section>

            <section aria-labelledby="reczne">
              <h2 id="reczne" i18n>Dopasowanie ręczne</h2>
              @if (rozrachunki().length > 0) {
                <fieldset>
                  <legend i18n>Rozrachunki, których dotyczy przelew</legend>
                  @for (r of rozrachunki(); track r.id) {
                    <div class="pasek">
                      <mat-checkbox [checked]="wybrane().has(r.id)" (change)="przelacz(r.id)">
                        {{ r.numer }}, {{ r.kontrahent.nazwa ?? '—' }}:
                        {{ r.saldo | kwota: r.waluta }}
                      </mat-checkbox>
                      @if (wybrane().has(r.id)) {
                        <mat-form-field appearance="outline" subscriptSizing="dynamic">
                          <mat-label i18n>Kwota (puste: ile się da)</mat-label>
                          <input
                            matInput
                            inputmode="decimal"
                            [name]="'kwota-' + r.id"
                            [ngModel]="wybrane().get(r.id)"
                            (ngModelChange)="ustawKwote(r.id, $event)"
                          />
                        </mat-form-field>
                      }
                    </div>
                  }
                </fieldset>
              }
              @if (meta(); as m) {
                <mkp-dostosuj-widok zasob="wyciagi.dopasowanie" (zapisano)="wczytajMetadane()" />
                <mkp-dynamic-form
                  [pola]="m.pola"
                  [uklad]="m.uklad?.uklad ?? null"
                  [wartosci]="poczatkowe"
                  [bledySerwera]="blad()"
                  [trwa]="trwa()"
                  [etykieta]="etykietaDopasuj()"
                  (zapisz)="dopasuj($event)"
                />
              }
            </section>
          }
          @if (pominiecie(); as a) {
            <form class="pasek" (ngSubmit)="pomin(a)">
              <mat-form-field appearance="outline">
                <mat-label i18n>Powód pominięcia</mat-label>
                <input matInput name="powod" maxlength="300" [(ngModel)]="powod" required />
              </mat-form-field>
              <button mat-stroked-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
            </form>
          }
        }
        <a mat-button routerLink="/wyciagi/parowanie" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .propozycje {
      list-style: none;
      padding: 0;
    }
    .propozycje li {
      padding: 12px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
    .powody {
      margin: 4px 0 8px;
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class TransakcjaEkran {
  private readonly http = inject(HttpClient);

  protected readonly dane = signal<TransakcjaParowania | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly propozycje = signal<Propozycja[]>([]);
  protected readonly rozrachunki = signal<Rozrachunek[]>([]);
  protected readonly wybrane = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly meta = signal<MetadaneParowania | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  /** Akcje z własnym formularzem na ekranie nie trafiają na pasek; pozostałe (także z wtyczek) tak. */
  protected readonly pasek = computed(() =>
    this.akcje().filter((a) => !['dopasuj', 'ignoruj'].includes(a.id) && a.enabled),
  );
  protected readonly moznaDopasowac = computed(() => this.wlaczona('dopasuj') !== null);
  protected readonly pominiecie = computed(() =>
    this.dane()?.transakcja.stan === 'Nowa' ? this.wlaczona('ignoruj') : null,
  );
  protected readonly etykietaDopasuj = computed(() => this.wlaczona('dopasuj')?.label ?? '');
  protected readonly poczatkowe = { cel: 'rozrachunki' };
  protected readonly procent = procent;
  protected powod = '';
  private id = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id = p.get('id') ?? '';
        void this.odswiez();
      });
  }

  protected opisPrzyjecia(p: Propozycja): string {
    const czego = [p.celNazwa, ...p.rozrachunki.map((r) => r.numer), p.okres].filter(Boolean);
    return $localize`Przyjmij: ${czego.join(', ')}:czego:`;
  }

  protected odswiez(): Promise<void> {
    return this.zapytaj(() => this.wczytaj());
  }

  protected przelacz(id: string): void {
    this.wybrane.update((w) => {
      const n = new Map(w);
      if (!n.delete(id)) {
        n.set(id, '');
      }
      return n;
    });
  }

  protected ustawKwote(id: string, kwota: string): void {
    this.wybrane.update((w) => new Map(w).set(id, kwota));
  }

  protected przyjmij(p: Propozycja): Promise<void> {
    return this.zapisz(`${this.url()}/akceptuj`, { klucz: p.klucz });
  }

  protected dopasuj(dane: Record<string, unknown>): Promise<void> {
    const alokacje =
      dane['cel'] === 'rozrachunki'
        ? [...this.wybrane()].map(([rozrachunekId, kwota]) => {
            const czysta = kwota.replace(/\s/g, '').replace(',', '.');
            return czysta ? { rozrachunekId, kwota: czysta } : { rozrachunekId };
          })
        : [];
    return this.zapisz(`${this.url()}/dopasuj`, {
      ...dane,
      automatycznie: dane['automatycznie'] === true,
      alokacje,
    });
  }

  protected async pomin(a: AkcjaZasobu): Promise<void> {
    await this.zapisz(a.href, { powod: this.powod });
    this.powod = '';
  }

  protected async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<MetadaneParowania>(`${URL_PAROWANIE}/metadane-formularza`),
      ),
    );
  }

  private wlaczona(id: string): AkcjaZasobu | null {
    return this.akcje().find((a) => a.id === id && a.enabled) ?? null;
  }

  private url(): string {
    return `${URL_TRANSAKCJE}/${this.id}`;
  }

  private zapisz(url: string, body: unknown): Promise<void> {
    return this.zapytaj(async () => {
      await firstValueFrom(this.http.post(url, body));
      await this.wczytaj();
    });
  }

  private async wczytaj(): Promise<void> {
    const o = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<TransakcjaParowania>>(this.url()),
    );
    this.dane.set(o.data);
    this.akcje.set(o._actions);
    this.wybrane.set(new Map());
    if (!this.moznaDopasowac()) {
      this.propozycje.set([]);
      this.rozrachunki.set([]);
      return;
    }
    const t = o.data.transakcja;
    const rodzaj = t.kwota.startsWith('-') ? 'Zobowiazanie' : 'Naleznosc';
    const [propozycje, strona] = await Promise.all([
      firstValueFrom(this.http.get<Propozycja[]>(`${this.url()}/propozycje`)),
      firstValueFrom(
        this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
          params: { rodzaj, otwarte: true, sort: 'termin', limit: 100 },
        }),
      ).catch(() => null), // bez wglądu w rozrachunki zostają pozostałe cele
      this.meta() ? Promise.resolve() : this.wczytajMetadane(),
    ]);
    this.propozycje.set(propozycje);
    this.rozrachunki.set((strona?.items ?? []).filter((r) => r.waluta === t.waluta));
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(mapujProblem(e, this.meta()?.pola.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}

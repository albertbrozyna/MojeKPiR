import { HttpClient, HttpHeaders } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { MetadanePola, OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Rozrachunek, URL_ROZRACHUNKI } from '../rozrachunki/rozrachunki-modele';
import {
  DanePrzelewu,
  MetadanePrzelewow,
  PaczkaPrzelewow,
  URL_PACZKI,
  bledyPozycji,
  danePozycji,
  scalPozycje,
} from './przelewy-modele';

const ROZRACHUNEK = 'rozrachunek';

interface Wiersz {
  klucz: number;
  opis: string;
  kontrahentId: string | null;
  dane: DanePrzelewu;
}

/** Nowa paczka albo zmiana paczki bez pliku: nagłówek (układ `przelewy.paczka`) i przelewy (układ `przelewy.pozycja`). */
@Component({
  selector: 'mkp-paczka-formularz',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    DataPipe,
    KwotaPipe,
    DostosujWidok,
    DynamicForm,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (id()) {
            <ng-container i18n>Zmień paczkę przelewów</ng-container>
          } @else {
            <ng-container i18n>Nowa paczka przelewów</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (id()) {
          <p i18n>Zapisanie zmian unieważnia sprawdzenie i zaakceptowane ryzyko.</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="przelewy.paczka" (zapisano)="odswiezUklady()" />
          <mkp-dynamic-form
            #naglowek
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="wartosci()"
            [bledySerwera]="bladNaglowka()"
            [tylkoPola]="true"
          />
        }
        <section aria-labelledby="przelewy">
          <h2 id="przelewy" i18n>Przelewy w paczce</h2>
          <ol>
            @for (w of wiersze(); track w.klucz) {
              <li>
                {{ w.opis }}:
                @if (w.dane.kwota) {
                  <strong>{{ w.dane.kwota | kwota: 'PLN' }}</strong>
                } @else {
                  <ng-container i18n>cała pozostała kwota</ng-container>
                }
                @if (w.dane.mpp) {
                  , <ng-container i18n>mechanizm podzielonej płatności</ng-container>
                }
                <button
                  mat-button
                  type="button"
                  [disabled]="trwa()"
                  [attr.aria-label]="opisPrzycisku('zmien', w)"
                  (click)="edytuj(w)"
                  i18n
                >
                  Zmień
                </button>
                <button
                  mat-button
                  type="button"
                  [disabled]="trwa()"
                  [attr.aria-label]="opisPrzycisku('usun', w)"
                  (click)="usun(w)"
                  i18n
                >
                  Usuń
                </button>
              </li>
            } @empty {
              <li class="puste" i18n>Wybierz zobowiązania albo dodaj podatek lub składki.</li>
            }
          </ol>
        </section>
        @if (edytowany(); as w) {
          <section aria-labelledby="przelew">
            <h2 id="przelew">{{ w.opis }}</h2>
            <mkp-dostosuj-widok zasob="przelewy.pozycja" (zapisano)="odswiezUklady()" />
            @for (n of [w.klucz]; track n) {
              <mkp-dynamic-form
                [pola]="polaPozycji()"
                [uklad]="metaPozycji()?.uklad?.uklad ?? null"
                [wartosci]="w.dane"
                [etykieta]="etykietaPozycji"
                (zapisz)="zatwierdzPozycje(w, $event)"
              >
                <button mat-button type="button" (click)="edytowany.set(null)" i18n>
                  Zamknij bez zmian
                </button>
              </mkp-dynamic-form>
            }
          </section>
        } @else {
          <button mat-stroked-button type="button" (click)="dodajPubliczny()" i18n>
            Dodaj podatek lub składki ZUS
          </button>
        }
        <section aria-labelledby="zobowiazania">
          <h2 id="zobowiazania" i18n>Zobowiązania do zapłaty</h2>
          <ul class="puste">
            @for (r of rozrachunki(); track r.id) {
              <li>
                <mat-checkbox [checked]="wybrane().has(r.id)" (change)="przelacz(r)">
                  {{ r.numer }}, {{ r.kontrahent.nazwa ?? '—' }}: {{ r.saldo | kwota: r.waluta }}
                  @if (r.termin) {
                    , <ng-container i18n>termin</ng-container> {{ r.termin | data }}
                  }
                </mat-checkbox>
              </li>
            } @empty {
              <li i18n>Nie ma otwartych zobowiązań w złotych wobec kontrahentów z kartoteki.</li>
            }
          </ul>
        </section>
        <div class="pasek">
          <button
            mat-flat-button
            type="button"
            [disabled]="trwa() || wiersze().length === 0"
            (click)="zapisz()"
            i18n
          >
            Zapisz paczkę
          </button>
          <a mat-button [routerLink]="id() ? ['/przelewy', id()] : ['/przelewy']" i18n>Wróć</a>
        </div>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .puste {
      list-style: none;
    }
    ul.puste {
      padding: 0;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PaczkaFormularz {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly naglowek = viewChild<DynamicForm>('naglowek');

  protected readonly id = signal<string | null>(null);
  protected readonly meta = signal<MetadanePrzelewow | null>(null);
  protected readonly metaPozycji = signal<MetadanePrzelewow | null>(null);
  protected readonly wartosci = signal<Record<string, unknown>>({});
  protected readonly wiersze = signal<Wiersz[]>([]);
  protected readonly edytowany = signal<Wiersz | null>(null);
  protected readonly rachunki = signal<{ value: string; label: string }[]>([]);
  protected readonly rozrachunki = signal<Rozrachunek[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly etykietaPozycji = $localize`Zatwierdź przelew`;
  protected readonly wybrane = computed(
    () => new Set(this.wiersze().map((w) => w.dane.rozrachunekId)),
  );
  /** Komunikat ogólny jest nad formularzem, więc nagłówek dostaje same błędy pól. */
  protected readonly bladNaglowka = computed(() => {
    const b = this.blad();
    return b && { ...b, komunikat: '', bledyOgolne: [] };
  });
  /** Zobowiązania wybiera się z listy, więc formularz pokazuje tylko rodzaje pasujące do przelewu. */
  protected readonly polaPozycji = computed<MetadanePola[]>(() => {
    const zRozrachunku = this.edytowany()?.dane.rodzaj === ROZRACHUNEK;
    return (this.metaPozycji()?.pola ?? []).map((p) =>
      p.name === 'rodzaj'
        ? {
            ...p,
            options: (p.options ?? []).filter((o) => (o.value === ROZRACHUNEK) === zRozrachunku),
          }
        : p.name === 'rachunekKontrahentaId'
          ? { ...p, options: this.rachunki() }
          : p,
    );
  });
  private licznik = 0;
  /** Ten sam klucz przy ponowieniu nie utworzy drugiej paczki. */
  private readonly klucz = crypto.randomUUID();

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id.set(p.get('id'));
        void this.zapytaj(() => this.wczytaj());
      });
  }

  protected opisPrzycisku(co: 'zmien' | 'usun', w: Wiersz): string {
    return co === 'zmien' ? $localize`Zmień: ${w.opis}:opis:` : $localize`Usuń: ${w.opis}:opis:`;
  }

  protected przelacz(r: Rozrachunek): void {
    if (this.wybrane().has(r.id)) {
      this.wiersze.update((l) => l.filter((w) => w.dane.rozrachunekId !== r.id));
      this.edytowany.set(null);
    } else {
      this.dodaj(`${r.kontrahent.nazwa ?? '—'}, ${r.numer}`, r.kontrahent.id, {
        rodzaj: ROZRACHUNEK,
        rozrachunekId: r.id,
      });
    }
  }

  protected dodajPubliczny(): void {
    this.edytowany.set({
      klucz: ++this.licznik,
      opis: $localize`Podatek lub składki ZUS`,
      kontrahentId: null,
      dane: { rodzaj: '' },
    });
  }

  protected edytuj(w: Wiersz): Promise<void> {
    return this.zapytaj(async () => {
      this.rachunki.set(w.kontrahentId ? await this.rachunkiKontrahenta(w.kontrahentId) : []);
      this.edytowany.set(w);
    });
  }

  protected usun(w: Wiersz): void {
    this.wiersze.update((l) => l.filter((x) => x.klucz !== w.klucz));
    this.edytowany.set(null);
  }

  protected zatwierdzPozycje(w: Wiersz, dane: Record<string, unknown>): void {
    const nowe = scalPozycje(w.dane, dane);
    const wiersz = { ...w, dane: nowe, opis: this.opisPublicznego(nowe) ?? w.opis };
    this.wiersze.update((l) =>
      l.some((x) => x.klucz === w.klucz)
        ? l.map((x) => (x.klucz === w.klucz ? wiersz : x))
        : [...l, wiersz],
    );
    this.edytowany.set(null);
  }

  protected zapisz(): Promise<void> {
    const naglowek = this.naglowek()?.zbierz();
    if (!naglowek) {
      return Promise.resolve();
    }
    return this.zapytaj(async () => {
      const dane = {
        ...this.wartosci(),
        ...naglowek,
        pozycje: this.wiersze().map((w) => w.dane),
      };
      const id = this.id();
      const p = await firstValueFrom(
        id
          ? this.http.put<PaczkaPrzelewow>(`${URL_PACZKI}/${id}`, dane)
          : this.http.post<PaczkaPrzelewow>(URL_PACZKI, dane, {
              headers: new HttpHeaders({ 'Idempotency-Key': this.klucz }),
            }),
      );
      await this.router.navigate(['/przelewy', p.id]);
    });
  }

  protected odswiezUklady(): Promise<void> {
    return this.zapytaj(() => this.wczytajMetadane());
  }

  private dodaj(opis: string, kontrahentId: string | null, dane: DanePrzelewu): void {
    this.wiersze.update((l) => [...l, { klucz: ++this.licznik, opis, kontrahentId, dane }]);
  }

  private opisPublicznego(d: DanePrzelewu): string | null {
    if (d.rodzaj === ROZRACHUNEK) {
      return null;
    }
    const nazwa = (pole: string, wartosc: string) =>
      this.metaPozycji()
        ?.pola.find((p) => p.name === pole)
        ?.options?.find((o) => o.value === wartosc)?.label ?? wartosc;
    return [nazwa('rodzaj', d.rodzaj), d.symbol && nazwa('symbol', d.symbol), d.okres]
      .filter(Boolean)
      .join(', ');
  }

  private async rachunkiKontrahenta(id: string): Promise<{ value: string; label: string }[]> {
    const lista = await firstValueFrom(
      this.http.get<{ id: string; numerMaskowany: string; waluta: string }[]>(
        `/api/v1/kontrahenci/${id}/rachunki`,
      ),
    );
    return lista
      .filter((r) => r.waluta === 'PLN')
      .map((r) => ({ value: r.id, label: r.numerMaskowany }));
  }

  private async wczytajMetadane(): Promise<void> {
    const [meta, metaPozycji] = await Promise.all([
      firstValueFrom(this.http.get<MetadanePrzelewow>(`${URL_PACZKI}/metadane-formularza`)),
      firstValueFrom(this.http.get<MetadanePrzelewow>(`${URL_PACZKI}/metadane-pozycji`)),
    ]);
    this.metaPozycji.set(metaPozycji);
    this.meta.set(meta);
  }

  private async wczytaj(): Promise<void> {
    const id = this.id();
    const [strona, paczka] = await Promise.all([
      firstValueFrom(
        this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
          params: { rodzaj: 'Zobowiazanie', otwarte: true, sort: 'termin', limit: 100 },
        }),
      ).catch(() => null), // bez wglądu w rozrachunki zostają podatki i składki
      id
        ? firstValueFrom(this.http.get<OdpowiedzZAkcjami<PaczkaPrzelewow>>(`${URL_PACZKI}/${id}`))
        : null,
      this.wczytajMetadane(),
    ]);
    this.rozrachunki.set(
      (strona?.items ?? []).filter(
        (r) => r.waluta === 'PLN' && r.kontrahent.id && !r.saldo.startsWith('-'),
      ),
    );
    if (paczka) {
      const p = paczka.data;
      this.wartosci.set({
        nazwa: p.nazwa,
        rachunekFirmyId: p.rachunekFirmyId,
        dataRealizacji: p.dataRealizacji,
        format: p.format,
      });
      this.wiersze.set([]);
      for (const x of p.pozycje) {
        const dane = danePozycji(x);
        this.dodaj(
          this.opisPublicznego(dane) ?? [x.odbiorca, x.tytul].filter(Boolean).join(', '),
          x.kontrahentId,
          dane,
        );
      }
    }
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
      const nazwy = this.meta()?.pola.map((p) => p.name) ?? [];
      const b = mapujProblem(e, nazwy);
      const pozycje = bledyPozycji(
        e,
        this.wiersze().map((w) => w.opis),
      );
      this.blad.set(pozycje?.length ? { ...b, bledyOgolne: pozycje } : b);
    } finally {
      this.trwa.set(false);
    }
  }
}

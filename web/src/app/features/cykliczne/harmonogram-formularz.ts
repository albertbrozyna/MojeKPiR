import { HttpClient, HttpHeaders } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
  viewChildren,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera } from '../../core/ui-engine/engine';
import { OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import {
  KontekstKatalogu,
  PropozycjaZKatalogu,
  WyborZKatalogu,
  wartosciZKatalogu,
} from '../faktury/wybor-z-katalogu';
import { rozdzielBledy } from '../kpir/spis-formularz';
import { dzis } from '../rozrachunki/rozrachunki-modele';
import {
  DaneHarmonogramu,
  Harmonogram,
  MetadaneCykliczne,
  PozycjaHarmonogramu,
  TerminHarmonogramu,
  URL_CYKLICZNE,
  ZmianaCeny,
  Zmienna,
  noweDane,
  nowaPozycja,
  opiszBlad,
  scalDane,
} from './cykliczne-modele';
import { TerminyLista } from './terminy-lista';

interface Wiersz {
  klucz: number;
  wartosci: PozycjaHarmonogramu;
  katalogId: string | null;
  zmiany: ZmianaCeny[];
}

/** Nowa faktura cykliczna (także z istniejącej faktury, `?faktura=`) albo jej zmiana, z podglądem najbliższych faktur liczonym na serwerze. */
@Component({
  selector: 'mkp-harmonogram-formularz',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DostosujWidok,
    DynamicForm,
    TerminyLista,
    WyborZKatalogu,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (id()) {
            <ng-container i18n>Zmień fakturę cykliczną</ng-container>
          } @else {
            <ng-container i18n>Nowa faktura cykliczna</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (automat()) {
          <p role="note" i18n>
            Ta faktura wystawia się automatycznie. Po zmianie kwoty, kontrahenta albo terminów
            program wróci do szkiców, dopóki nie potwierdzisz automatu ponownie.
          </p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of b.bledyOgolne; track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (meta(); as m) {
          <mkp-dostosuj-widok zasob="faktury_cykliczne.formularz" (zapisano)="odswiezUklady()" />
          <mkp-dynamic-form
            #naglowek
            [pola]="m.pola"
            [uklad]="m.uklad?.uklad ?? null"
            [wartosci]="dane()"
            [bledySerwera]="bladNaglowka()"
            [tylkoPola]="true"
          />

          <h2 i18n>Pozycje</h2>
          <mkp-dostosuj-widok zasob="faktury_cykliczne.pozycja" (zapisano)="odswiezUklady()" />
          @for (w of wiersze(); track w.klucz; let i = $index) {
            <section class="pozycja" [attr.aria-label]="etykietaPozycji(i)">
              <h3>{{ etykietaPozycji(i) }}</h3>
              @if (m.katalog) {
                <mkp-wybor-z-katalogu
                  [kontekst]="kontekstKatalogu"
                  (wybrano)="wstawZKatalogu(w.klucz, i, $event)"
                />
              }
              <mkp-dynamic-form
                #pozycja
                [pola]="m.polaPozycji"
                [uklad]="m.ukladPozycji?.uklad ?? null"
                [wartosci]="w.wartosci"
                [bledySerwera]="bledyPozycji()[i] ?? null"
                [tylkoPola]="true"
              />
              @if (w.katalogId) {
                <p>
                  <ng-container i18n>Pozycja z katalogu</ng-container>
                  <button
                    mat-button
                    type="button"
                    (click)="zmien(w.klucz, { katalogId: null })"
                    i18n
                  >
                    Odłącz od katalogu
                  </button>
                </p>
              }
              @for (z of w.zmiany; track $index; let j = $index) {
                <div class="pasek">
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Nowa cena od dnia</mat-label>
                    <input
                      matInput
                      type="date"
                      [ngModel]="z.od"
                      (ngModelChange)="zmienCene(w, j, { od: $event })"
                    />
                  </mat-form-field>
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Nowa cena</mat-label>
                    <input
                      matInput
                      inputmode="decimal"
                      [ngModel]="z.cena"
                      (ngModelChange)="zmienCene(w, j, { cena: $event })"
                    />
                  </mat-form-field>
                  <button mat-button type="button" (click)="usunCene(w, j)" i18n>
                    Usuń zmianę ceny
                  </button>
                </div>
              }
              <div class="pasek">
                <button mat-button type="button" (click)="dodajCene(w)" i18n>
                  Zaplanuj zmianę ceny
                </button>
                @if (wiersze().length > 1) {
                  <button mat-button type="button" (click)="usun(w.klucz)" i18n>
                    Usuń pozycję
                  </button>
                }
              </div>
            </section>
          }
          <button mat-stroked-button type="button" (click)="dodaj()" i18n>Dodaj pozycję</button>

          <details>
            <summary i18n>Zmienne do nazw pozycji i uwag</summary>
            <ul>
              @for (z of zmienne(); track z.kod) {
                <li>
                  <code>{{ nawiasy(z.kod) }}</code> — {{ z.opis }} ({{ z.przyklad }})
                </li>
              }
            </ul>
          </details>

          @if (podglad(); as p) {
            <section aria-labelledby="podglad">
              <h2 id="podglad" i18n>Najbliższe faktury</h2>
              <mkp-terminy-lista [terminy]="p" />
            </section>
          }
          <div class="pasek">
            <button mat-flat-button type="button" [disabled]="trwa()" (click)="zapisz()" i18n>
              Zapisz
            </button>
            <button mat-stroked-button type="button" [disabled]="trwa()" (click)="pokaz()" i18n>
              Pokaż najbliższe faktury
            </button>
            <a
              mat-button
              [routerLink]="id() ? ['/faktury-cykliczne', id()] : ['/faktury-cykliczne']"
              i18n
              >Wróć</a
            >
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
    }
    .pozycja {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 4px;
      padding: 8px 12px;
      margin-bottom: 8px;
    }
    .pozycja h3 {
      margin: 0 0 8px;
      font: var(--mat-sys-title-small);
    }
    details {
      margin: 16px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class HarmonogramFormularz {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly naglowek = viewChild<DynamicForm>('naglowek');
  private readonly formularze = viewChildren<DynamicForm>('pozycja');

  protected readonly id = signal<string | null>(null);
  protected readonly automat = signal(false);
  protected readonly meta = signal<MetadaneCykliczne | null>(null);
  protected readonly dane = signal<DaneHarmonogramu>({ pozycje: [] });
  protected readonly wiersze = signal<Wiersz[]>([]);
  protected readonly zmienne = signal<Zmienna[]>([]);
  protected readonly podglad = signal<TerminHarmonogramu[] | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bledy = signal<BladZSerwera | null>(null);
  protected readonly bledyPozycji = signal<Record<number, BladZSerwera>>({});
  protected readonly trwa = signal(false);
  /** Komunikat ogólny jest nad formularzem, więc nagłówek dostaje same błędy pól. */
  protected readonly bladNaglowka = computed(() => {
    const b = this.bledy();
    return b && { ...b, komunikat: '', bledyOgolne: [] };
  });
  private licznik = 0;
  /** Ten sam klucz przy ponowieniu nie utworzy drugiego harmonogramu. */
  private readonly klucz = crypto.randomUUID();

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((p) => {
      this.id.set(p.get('id'));
      void this.zapytaj(() => this.wczytaj());
    });
  }

  protected etykietaPozycji(i: number): string {
    const nr = i + 1;
    return $localize`Pozycja ${nr}`;
  }

  protected nawiasy(kod: string): string {
    return `{${kod}}`;
  }

  protected readonly kontekstKatalogu = (): KontekstKatalogu => {
    const n = this.naglowek()?.odczytaj() ?? {};
    const tekst = (v: unknown) => (typeof v === 'string' && v ? v : null);
    return {
      metodaLiczenia: tekst(n['metodaLiczenia']),
      waluta: tekst(n['waluta']),
      naDzien: tekst(n['dataPoczatku']),
    };
  };

  protected wstawZKatalogu(klucz: number, i: number, p: PropozycjaZKatalogu): void {
    this.formularze()[i]?.uzupelnij(wartosciZKatalogu(p));
    this.zmien(klucz, { katalogId: p.pozycjaKataloguId });
  }

  protected zmien(klucz: number, zmiana: Partial<Wiersz>): void {
    this.wiersze.update((l) => l.map((w) => (w.klucz === klucz ? { ...w, ...zmiana } : w)));
  }

  protected dodajCene(w: Wiersz): void {
    this.zmien(w.klucz, { zmiany: [...w.zmiany, { od: '', cena: '' }] });
  }

  protected zmienCene(w: Wiersz, nr: number, zmiana: Partial<ZmianaCeny>): void {
    this.zmien(w.klucz, { zmiany: w.zmiany.map((z, i) => (i === nr ? { ...z, ...zmiana } : z)) });
  }

  protected usunCene(w: Wiersz, nr: number): void {
    this.zmien(w.klucz, { zmiany: w.zmiany.filter((_, i) => i !== nr) });
  }

  protected dodaj(): void {
    this.wiersze.update((l) => [...l, this.wiersz(nowaPozycja())]);
  }

  protected usun(klucz: number): void {
    this.wiersze.update((l) => l.filter((w) => w.klucz !== klucz));
    this.bledyPozycji.set({});
  }

  protected pokaz(): Promise<void> {
    const dane = this.zbierz();
    return dane
      ? this.zapytaj(async () => {
          const id = this.id();
          this.podglad.set(
            await firstValueFrom(
              this.http.post<TerminHarmonogramu[]>(`${URL_CYKLICZNE}/podglad`, dane, {
                params: id ? { id } : {},
              }),
            ),
          );
        })
      : Promise.resolve();
  }

  protected zapisz(): Promise<void> {
    const dane = this.zbierz();
    return dane
      ? this.zapytaj(async () => {
          const id = this.id();
          const h = await firstValueFrom(
            id
              ? this.http.put<Harmonogram>(`${URL_CYKLICZNE}/${id}`, dane)
              : this.http.post<Harmonogram>(URL_CYKLICZNE, dane, {
                  headers: new HttpHeaders({ 'Idempotency-Key': this.klucz }),
                }),
          );
          await this.router.navigate(['/faktury-cykliczne', h.id]);
        })
      : Promise.resolve();
  }

  protected odswiezUklady(): Promise<void> {
    return this.zapytaj(() => this.wczytajMetadane());
  }

  private zbierz(): DaneHarmonogramu | null {
    const naglowek = this.naglowek()?.zbierz() ?? null;
    const pozycje = this.formularze().map((f) => f.zbierz());
    const wiersze = this.wiersze();
    if (
      naglowek === null ||
      pozycje.some((p) => p === null) ||
      wiersze.some((w) => w.zmiany.some((z) => !z.od || !z.cena.trim()))
    ) {
      this.blad.set({
        status: 0,
        komunikat: $localize`Popraw zaznaczone pola i uzupełnij zaplanowane zmiany ceny.`,
        kod: null,
        traceId: null,
        bledyPol: {},
        bledyOgolne: [],
      });
      return null;
    }
    return scalDane(
      this.dane(),
      naglowek,
      wiersze.map((w, i) => ({
        ...w.wartosci,
        ...pozycje[i],
        pozycjaKataloguId: w.katalogId,
        zmianyCeny: w.zmiany.map((z) => ({ od: z.od, cena: z.cena.trim().replace(',', '.') })),
      })),
    );
  }

  private wiersz(p: PozycjaHarmonogramu): Wiersz {
    return {
      klucz: ++this.licznik,
      wartosci: p,
      katalogId: p.pozycjaKataloguId ?? null,
      zmiany: [...(p.zmianyCeny ?? [])],
    };
  }

  private async wczytajMetadane(): Promise<void> {
    this.meta.set(
      await firstValueFrom(
        this.http.get<MetadaneCykliczne>(`${URL_CYKLICZNE}/metadane-formularza`),
      ),
    );
  }

  private async wczytaj(): Promise<void> {
    const id = this.id();
    const faktura = this.route.snapshot.queryParamMap.get('faktura');
    let dane = noweDane(dzis());
    if (id) {
      const h = (
        await firstValueFrom(
          this.http.get<OdpowiedzZAkcjami<Harmonogram>>(`${URL_CYKLICZNE}/${id}`),
        )
      ).data;
      this.automat.set(h.tryb !== 'Szkic');
      dane = h.dane ?? dane;
    } else if (faktura) {
      dane = await firstValueFrom(
        this.http.get<DaneHarmonogramu>(`${URL_CYKLICZNE}/z-faktury/${faktura}`),
      );
    }
    this.dane.set(dane);
    this.wiersze.set(dane.pozycje.map((p) => this.wiersz(p)));
    await this.wczytajMetadane();
    this.zmienne.set(
      await firstValueFrom(
        this.http.get<Zmienna[]>(`${URL_CYKLICZNE}/zmienne`, {
          params: dane.jezyk ? { jezyk: dane.jezyk } : {},
        }),
      ),
    );
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    this.trwa.set(true);
    this.blad.set(null);
    this.bledy.set(null);
    this.bledyPozycji.set({});
    try {
      await praca();
    } catch (e) {
      const m = this.meta();
      const b = rozdzielBledy(
        e,
        m?.pola.map((p) => p.name) ?? [],
        m?.polaPozycji.map((p) => p.name) ?? [],
      );
      this.bledy.set(b.naglowek);
      this.bledyPozycji.set(b.pozycje);
      this.blad.set({ ...opiszBlad(e), bledyOgolne: b.naglowek.bledyOgolne });
    } finally {
      this.trwa.set(false);
    }
  }
}

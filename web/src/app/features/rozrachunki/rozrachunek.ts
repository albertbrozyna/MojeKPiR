import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { PlatnoscFormularz } from './platnosc-formularz';
import {
  Rozrachunek,
  URL_PLATNOSCI,
  URL_ROZRACHUNKI,
  dzis,
  etykietaKierunku,
  etykietaStatusuRozrachunku,
} from './rozrachunki-modele';

/** Rozrachunek: saldo, zapłaty i korekty; rejestracja płatności, potrącenie i cofnięcie przypisania. */
@Component({
  selector: 'mkp-rozrachunek',
  imports: [RouterLink, MatButtonModule, MatCardModule, KwotaPipe, PlatnoscFormularz],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Rozrachunek</ng-container> {{ rozrachunek()?.numer }}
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
        @if (rozrachunek(); as r) {
          <p>
            @if (r.rodzaj === 'Naleznosc') {
              <ng-container i18n>Należność od:</ng-container>
            } @else {
              <ng-container i18n>Zobowiązanie wobec:</ng-container>
            }
            {{ r.kontrahent.nazwa ?? '—' }} {{ r.kontrahent.nip ?? '' }}
            @if (dokument(); as d) {
              — <a [routerLink]="d" i18n>dokument źródłowy</a>
            }
          </p>
          <dl>
            <dt i18n>Status</dt>
            <dd>
              {{ status(r.status) }}
              @if (r.przeterminowany) {
                <span class="blad">
                  (<ng-container i18n>dni po terminie:</ng-container> {{ r.dniPoTerminie }})
                </span>
              }
            </dd>
            <dt i18n>Data dokumentu</dt>
            <dd>{{ r.dataDokumentu }}</dd>
            <dt i18n>Termin płatności</dt>
            <dd>{{ r.termin ?? '—' }}</dd>
            <dt i18n>Kwota</dt>
            <dd>{{ r.kwota | kwota: r.waluta }}</dd>
            <dt i18n>Zapłacono</dt>
            <dd>{{ r.rozliczono | kwota: r.waluta }}</dd>
            <dt i18n>Pozostało</dt>
            <dd>
              <strong>{{ r.saldo | kwota: r.waluta }}</strong>
            </dd>
            @if (r.uwagi) {
              <dt i18n>Uwagi</dt>
              <dd>{{ r.uwagi }}</dd>
            }
          </dl>
          @if (r.zmiany.length > 0) {
            <h2 i18n>Korekty</h2>
            <ul>
              @for (z of r.zmiany; track z.dokumentId) {
                <li>{{ z.data }} — {{ z.numer }}: {{ z.kwota | kwota: r.waluta }}</li>
              }
            </ul>
          }
          <h2 i18n>Zapłaty</h2>
          <ul>
            @for (z of r.zaplaty; track z.platnoscId) {
              <li>
                <a [routerLink]="['/platnosci', z.platnoscId]">{{ z.data }}</a>
                — {{ kierunek(z.kierunek) }} {{ z.kwota | kwota: r.waluta }} {{ z.opis ?? '' }}
                @if (z.zrodlo !== 'Kompensata' && mozeEdytowac()) {
                  <button
                    mat-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="cofnij(z.platnoscId)"
                    i18n
                  >
                    Cofnij przypisanie
                  </button>
                }
              </li>
            } @empty {
              <li i18n>Brak zapłat.</li>
            }
          </ul>
          <div class="pasek">
            @for (a of akcje(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.aria-describedby]="a.enabled ? null : 'powod-' + a.id"
                (click)="wykonaj(a)"
              >
                {{ a.label }}
              </button>
              @if (!a.enabled && a.disabledReason) {
                <span [id]="'powod-' + a.id">{{ a.disabledReason }}</span>
              }
            }
          </div>
          @if (tryb() === 'zaplata') {
            <h2 i18n>Nowa płatność</h2>
            <mkp-platnosc-formularz [rozrachunek]="r" (zapisano)="zaplacono()" />
          }
          @if (tryb() === 'kompensata') {
            <h2 i18n>Potrącenie</h2>
            <p i18n>Wybierz rozrachunek tego samego kontrahenta. Potrąci się mniejsze z sald.</p>
            <ul>
              @for (k of kandydaci(); track k.id) {
                <li>
                  {{ k.numer }} ({{ k.dataDokumentu }}): {{ k.saldo | kwota: k.waluta }}
                  <button
                    mat-stroked-button
                    type="button"
                    [disabled]="trwa()"
                    [attr.aria-label]="etykietaPotracenia(k)"
                    (click)="potrac(k)"
                    i18n
                  >
                    Potrąć
                  </button>
                </li>
              } @empty {
                <li i18n>Nie ma otwartych rozrachunków do potrącenia.</li>
              }
            </ul>
          }
        }
        @if (poTerminie()) {
          <a
            mat-stroked-button
            routerLink="/windykacja/nowe"
            [queryParams]="{ rozrachunek: rozrachunek()?.id }"
            i18n
            >Wezwanie lub nota odsetkowa</a
          >
        }
        <a mat-button routerLink="/rozrachunki" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
    }
    dd {
      margin: 0;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class RozrachunekEkran {
  private readonly http = inject(HttpClient);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly rozrachunek = signal<Rozrachunek | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly kandydaci = signal<Rozrachunek[]>([]);
  protected readonly tryb = signal<'zaplata' | 'kompensata' | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly status = etykietaStatusuRozrachunku;
  protected readonly kierunek = etykietaKierunku;
  /** Akcje przychodzą tylko z uprawnieniem, więc ich obecność oznacza prawo do zmian. */
  protected readonly mozeEdytowac = computed(() => this.akcje().length > 0);
  protected readonly dokument = computed(() => {
    const r = this.rozrachunek();
    const sciezki: Record<string, string> = { Zakup: '/zakupy', Nota: '/windykacja' };
    return r?.dokumentId ? [sciezki[r.zrodlo] ?? '/faktury', r.dokumentId] : null;
  });
  /** Także po spóźnionej zapłacie: odsetki nadal się należą. */
  protected readonly poTerminie = computed(() => {
    const r = this.rozrachunek();
    return r?.rodzaj === 'Naleznosc' && r.status !== 'Anulowany' && !!r.termin && r.termin < dzis();
  });
  private id = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id = p.get('id') ?? '';
        this.tryb.set(null);
        void this.zapytaj(() => this.wczytaj());
      });
  }

  protected etykietaPotracenia(k: Rozrachunek): string {
    return $localize`Potrąć z ${k.numer}:numer:`;
  }

  protected async wykonaj(a: AkcjaZasobu): Promise<void> {
    this.komunikat.set(null);
    if (a.id === 'zaplata') {
      this.tryb.set('zaplata');
    } else if (a.id === 'kompensata') {
      await this.zapytaj(async () => {
        this.kandydaci.set(await this.przeciwne());
        this.tryb.set('kompensata');
      });
    } else if (await this.potwierdzenie.zapytaj($localize`Anulować ten rozrachunek?`)) {
      await this.zapytaj(async () => {
        await firstValueFrom(this.http.post(a.href, null));
        await this.wczytaj();
      });
    }
  }

  protected async zaplacono(): Promise<void> {
    this.tryb.set(null);
    this.komunikat.set($localize`Płatność zapisana.`);
    await this.zapytaj(() => this.wczytaj());
  }

  protected async cofnij(platnoscId: string): Promise<void> {
    await this.zapytaj(async () => {
      await firstValueFrom(this.http.delete(`${URL_PLATNOSCI}/${platnoscId}/alokacje/${this.id}`));
      await this.wczytaj();
      this.komunikat.set($localize`Przypisanie cofnięte. Kwota płatności jest znowu wolna.`);
    });
  }

  protected async potrac(k: Rozrachunek): Promise<void> {
    const naleznosc = this.rozrachunek()?.rodzaj === 'Naleznosc';
    await this.zapytaj(async () => {
      await firstValueFrom(
        this.http.post(`${URL_ROZRACHUNKI}/kompensata`, {
          naleznoscId: naleznosc ? this.id : k.id,
          zobowiazanieId: naleznosc ? k.id : this.id,
          data: dzis(),
        }),
      );
      this.tryb.set(null);
      await this.wczytaj();
      this.komunikat.set($localize`Potrącenie zapisane.`);
    });
  }

  private async przeciwne(): Promise<Rozrachunek[]> {
    const r = this.rozrachunek();
    const szukaj = r?.kontrahent.id ? null : (r?.kontrahent.nip ?? null);
    if (!r || (!r.kontrahent.id && !szukaj)) {
      return [];
    }
    const strona = await firstValueFrom(
      this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
        params: {
          rodzaj: r.rodzaj === 'Naleznosc' ? 'Zobowiazanie' : 'Naleznosc',
          otwarte: true,
          limit: 100,
          ...(r.kontrahent.id ? { kontrahentId: r.kontrahent.id } : { q: szukaj ?? '' }),
        },
      }),
    );
    return strona.items.filter((k) => !k.saldo.startsWith('-') && k.waluta === r.waluta);
  }

  private async wczytaj(): Promise<void> {
    const o = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<Rozrachunek>>(`${URL_ROZRACHUNKI}/${this.id}`),
    );
    this.rozrachunek.set(o.data);
    this.akcje.set(o._actions);
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(mapujProblem(e, []));
    } finally {
      this.trwa.set(false);
    }
  }
}

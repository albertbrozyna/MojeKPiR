import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { PlatnoscFormularz } from './platnosc-formularz';
import {
  Platnosc,
  RoznicaKursowa,
  Rozrachunek,
  URL_PLATNOSCI,
  URL_ROZNICE,
  URL_ROZRACHUNKI,
  etykietaKierunku,
  etykietaRoznicy,
  kierunekRozliczenia,
} from './rozrachunki-modele';

/** Nowa płatność albo podgląd zapisanej: przypisania do rozrachunków i anulowanie z powodem. */
@Component({
  selector: 'mkp-platnosc',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    KwotaPipe,
    PlatnoscFormularz,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (nowa()) {
            <ng-container i18n>Nowa płatność</ng-container>
          } @else {
            <ng-container i18n>Płatność</ng-container> {{ platnosc()?.data }}
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of bledyPol(b); track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (nowa()) {
          <mkp-platnosc-formularz (zapisano)="otworz($event)" />
        }
        @if (platnosc(); as p) {
          @if (p.anulowana) {
            <p role="note">
              <ng-container i18n>Płatność anulowana. Powód:</ng-container> {{ p.powodAnulowania }}
            </p>
          }
          @for (o of p.ostrzezenia ?? []; track o) {
            <p role="note" class="blad">{{ o }}</p>
          }
          <p>
            {{ kierunek(p.kierunek) }}: <strong>{{ p.kwota | kwota: p.waluta }}</strong>
            {{ p.kontrahentNazwa ?? '' }} {{ p.opis ?? '' }}
          </p>
          <p>
            <ng-container i18n>Nieprzypisane:</ng-container>
            {{ p.nierozliczono | kwota: p.waluta }}
          </p>
          <h2 i18n>Przypisane rozrachunki</h2>
          <ul>
            @for (a of p.alokacje; track a.rozrachunekId) {
              <li>
                <a [routerLink]="['/rozrachunki', a.rozrachunekId]">{{ a.numer ?? '—' }}</a>:
                {{ a.kwota | kwota: p.waluta }}
              </li>
            } @empty {
              <li i18n>Brak przypisań.</li>
            }
          </ul>
          @if (p.waluta !== 'PLN') {
            <h2 i18n>Różnice kursowe</h2>
            <ul>
              @for (r of roznice(); track r.id) {
                <li>
                  {{ r.numer }}: {{ rodzajRoznicy(r.rodzaj) }}
                  <strong>{{ r.kwota | kwota: 'PLN' }}</strong>
                  <ng-container i18n
                    >— podstawa {{ r.kwotaWaluty | kwota: r.waluta }}, kurs dokumentu
                    {{ r.kursDokumentu }}, kurs zapłaty {{ r.kursZaplaty }}</ng-container
                  >
                  @if (r.cofnieta) {
                    <ng-container i18n>(cofnięta)</ng-container>
                  }
                  @if (r.kursDoWyjasnienia) {
                    <p role="note" i18n>
                      Kurs banku mocno odbiega od średniego kursu NBP — zachowaj potwierdzenie z
                      banku, bo urząd może o nie zapytać.
                    </p>
                  }
                </li>
              } @empty {
                <li i18n>Brak. Różnica pojawia się chwilę po zapłacie dokumentu.</li>
              }
            </ul>
          }
          @if (mozePrzypisac()) {
            <h2 i18n>Otwarte rozrachunki</h2>
            <ul>
              @for (r of otwarte(); track r.id) {
                <li>
                  {{ r.numer }} {{ r.kontrahent.nazwa ?? '' }}: {{ r.saldo | kwota: r.waluta }}
                  <button
                    mat-stroked-button
                    type="button"
                    [disabled]="trwa()"
                    [attr.aria-label]="etykietaPrzypisania(r)"
                    (click)="przypisz(r)"
                    i18n
                  >
                    Przypisz
                  </button>
                </li>
              } @empty {
                <li i18n>Nie ma rozrachunków pasujących do tej płatności.</li>
              }
            </ul>
          }
          @if (akcjaAnulowania(); as a) {
            <form class="pasek" (ngSubmit)="anuluj(a)">
              <mat-form-field appearance="outline">
                <mat-label i18n>Powód anulowania</mat-label>
                <input matInput name="powod" maxlength="300" [(ngModel)]="powod" required />
              </mat-form-field>
              <button mat-stroked-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
            </form>
          }
        }
        <a mat-button routerLink="/platnosci" i18n>Wróć do listy</a>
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
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PlatnoscEkran {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  protected readonly nowa = signal(false);
  protected readonly platnosc = signal<Platnosc | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly otwarte = signal<Rozrachunek[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly trwa = signal(false);
  protected readonly kierunek = etykietaKierunku;
  protected readonly rodzajRoznicy = etykietaRoznicy;
  protected readonly roznice = signal<RoznicaKursowa[]>([]);
  protected readonly mozePrzypisac = computed(() =>
    this.akcje().some((a) => a.id === 'przypisz' && a.enabled),
  );
  protected readonly akcjaAnulowania = computed(
    () => this.akcje().find((a) => a.id === 'anuluj' && a.enabled) ?? null,
  );
  protected powod = '';
  private id = '';

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed())
      .subscribe((p) => {
        this.id = p.get('id') ?? '';
        this.nowa.set(this.id === '');
        this.platnosc.set(null);
        this.akcje.set([]);
        if (this.id) {
          void this.zapytaj(() => this.wczytaj());
        }
      });
  }

  protected bledyPol(b: BladZSerwera): string[] {
    return [...Object.values(b.bledyPol).flat(), ...b.bledyOgolne];
  }

  protected etykietaPrzypisania(r: Rozrachunek): string {
    return $localize`Przypisz do ${r.numer}:numer:`;
  }

  protected async otworz(p: Platnosc): Promise<void> {
    await this.router.navigate(['/platnosci', p.id]);
  }

  protected async przypisz(r: Rozrachunek): Promise<void> {
    await this.zapytaj(async () => {
      await firstValueFrom(
        this.http.post(`${URL_PLATNOSCI}/${this.id}/alokacje`, { rozrachunekId: r.id }),
      );
      await this.wczytaj();
    });
  }

  protected async anuluj(a: AkcjaZasobu): Promise<void> {
    await this.zapytaj(async () => {
      await firstValueFrom(this.http.post(a.href, { powod: this.powod }));
      await this.wczytaj();
    });
  }

  private async wczytaj(): Promise<void> {
    const o = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<Platnosc>>(`${URL_PLATNOSCI}/${this.id}`),
    );
    this.platnosc.set(o.data);
    this.akcje.set(o._actions);
    if (o.data.waluta !== 'PLN') {
      const roznice = await firstValueFrom(
        this.http.get<StronaKursorowa<RoznicaKursowa>>(URL_ROZNICE, {
          params: { platnoscId: this.id, limit: 100 },
        }),
      );
      this.roznice.set(roznice.items);
    }
    if (this.mozePrzypisac()) {
      const kontrahent = o.data.kontrahentId;
      const strona = await firstValueFrom(
        this.http.get<StronaKursorowa<Rozrachunek>>(URL_ROZRACHUNKI, {
          params: {
            otwarte: true,
            limit: 100,
            ...(kontrahent ? { kontrahentId: kontrahent } : {}),
          },
        }),
      );
      this.otwarte.set(
        strona.items.filter(
          (r) => r.waluta === o.data.waluta && kierunekRozliczenia(r) === o.data.kierunek,
        ),
      );
    }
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

import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { DynamicList } from '../../shared/ui/dynamic-list';
import type { ImportKsef, MetadaneUzgodnieniaKsef, UzgodnienieKsef } from './ksef-model';

const URL = '/api/v1/ksef/uzgodnienie';
const IMPORT = '/api/v1/ksef/sprzedaz/import';

/** Pierwszy i ostatni dzień miesiąca `RRRR-MM`, bez obiektu `Date` w strefie przeglądarki. */
export function dniMiesiaca(miesiac: string): { od: string; do: string } {
  const [rok = 0, m = 1] = miesiac.split('-').map(Number);
  const dni = new Date(Date.UTC(rok, m, 0)).getUTCDate();
  return { od: `${miesiac}-01`, do: `${miesiac}-${String(dni).padStart(2, '0')}` };
}

/** Miesiąc `RRRR-MM` przesunięty o podaną liczbę miesięcy. */
export function przesunMiesiac(miesiac: string, o: number): string {
  const [rok = 0, m = 1] = miesiac.split('-').map(Number);
  const n = rok * 12 + (m - 1) + o;
  return `${Math.floor(n / 12)}-${String((n % 12) + 1).padStart(2, '0')}`;
}

/** Uzgodnienie z KSeF (06c-3): podsumowanie okresu, pobieranie listy sprzedaży i lista różnic (układ `ksef.uzgodnienie`). */
@Component({
  selector: 'mkp-uzgodnienie-ksef',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DostosujWidok,
    DynamicForm,
    DynamicList,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><h1 mat-card-title i18n>Uzgodnienie z KSeF</h1></mat-card-header>
      <mat-card-content>
        <form class="pasek" [formGroup]="okres" (ngSubmit)="pokaz()">
          <button mat-button type="button" [disabled]="trwa()" (click)="miesiac(-1)" i18n>
            Poprzedni miesiąc
          </button>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label i18n>Od dnia</mat-label>
            <input matInput type="date" formControlName="od" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label i18n>Do dnia</mat-label>
            <input matInput type="date" formControlName="do" />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Pokaż</button>
          <button mat-button type="button" [disabled]="trwa()" (click)="miesiac(1)" i18n>
            Następny miesiąc
          </button>
        </form>
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (dane(); as d) {
          <p class="stan" role="status">
            @switch (d.stan) {
              @case ('Zgodne') {
                <ng-container i18n>Wszystko się zgadza.</ng-container>
              }
              @case ('Roznice') {
                <ng-container i18n>Są różnice do załatwienia.</ng-container>
              }
              @default {
                <ng-container i18n>
                  Nie widać różnic, ale danych z KSeF brakuje — sprawdź uwagi poniżej.
                </ng-container>
              }
            }
          </p>
          @if (!d.polaczenie) {
            <p role="note">
              <ng-container i18n>Firma nie ma połączenia z KSeF.</ng-container>
              <a routerLink="/ksef" i18n>Ustaw połączenie</a>
            </p>
          }
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Podsumowanie"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <td></td>
                  <th scope="col" i18n>W programie</th>
                  <th scope="col" i18n>W KSeF</th>
                  <th scope="col" i18n>Do poprawy</th>
                  <th scope="col" i18n>Do sprawdzenia</th>
                  <th scope="col" i18n>Wyjaśnione</th>
                  <th scope="col" i18n>Dane z KSeF na</th>
                </tr>
              </thead>
              <tbody>
                @for (s of strony(); track s.nazwa) {
                  <tr>
                    <th scope="row">{{ s.nazwa }}</th>
                    <td>{{ s.dane.wProgramie }}</td>
                    <td>{{ s.dane.wKsef }}</td>
                    <td>{{ s.dane.bledy }}</td>
                    <td>{{ s.dane.ostrzezenia }}</td>
                    <td>{{ s.dane.wyjasnione }}</td>
                    <td>
                      @if (s.dane.kompletneDo) {
                        {{ czas(s.dane.kompletneDo) }}
                      } @else {
                        <ng-container i18n>nie pobrano</ng-container>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @for (s of strony(); track s.nazwa) {
            @for (u of s.dane.uwagi; track u) {
              <p role="note">{{ s.nazwa }}: {{ u }}</p>
            }
          }
          @if (d.liczniki.length > 0) {
            <h2 i18n>Rodzaje różnic</h2>
            <ul>
              @for (l of d.liczniki; track l.regula) {
                <li>
                  {{ l.tytul }}: {{ l.otwarte }}
                  @if (l.wyjasnione > 0) {
                    <ng-container i18n>(wyjaśnione: {{ l.wyjasnione }})</ng-container>
                  }
                </li>
              }
            </ul>
          }
        }
        @if (importSprzedazy(); as s) {
          <h2 i18n>Lista sprzedaży z KSeF</h2>
          @if (!s.wlaczone) {
            <p role="note" i18n>
              Pobieranie z KSeF jest wyłączone w konfiguracji programu. Włącza je osoba, która
              zarządza serwerem.
            </p>
          }
          @if (s.atrapa) {
            <p role="note" i18n>
              Program działa z symulatorem KSeF. Lista nie pochodzi z systemu ministerstwa.
            </p>
          }
          <p>
            @if (s.automatyczny) {
              <ng-container i18n
                >Pobieranie automatyczne co {{ s.interwalMinut }} min.</ng-container
              >
            } @else {
              <ng-container i18n>Pobieranie automatyczne jest wyłączone.</ng-container>
            }
            <a routerLink="/ksef/zakupy" i18n>Pobieranie zakupów ustawisz osobno</a>
          </p>
          @if (s.blad) {
            <p class="blad">{{ s.blad }}</p>
          }
          <div class="pasek">
            @for (a of akcje(); track a.id) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="!a.enabled || trwa()"
                [attr.title]="a.disabledReason"
                (click)="wybierz(a)"
              >
                {{ a.label }}
              </button>
            }
          </div>
          @if (edycja() && meta(); as m) {
            <mkp-dostosuj-widok zasob="ksef.sprzedaz_import" (zapisano)="wczytaj()" />
            <mkp-dynamic-form
              [pola]="m.importSprzedazy"
              [uklad]="m.ukladImportuSprzedazy?.uklad ?? null"
              [wartosci]="wartosci()"
              [bledySerwera]="bladFormularza()"
              [trwa]="trwa()"
              (zapisz)="zapisz($event)"
            />
          }
        }
        <h2 i18n>Różnice</h2>
        <p><a routerLink="/raporty" i18n>Pobierz lub wydrukuj raport „Uzgodnienie z KSeF”</a></p>
        <mkp-dostosuj-widok zasob="ksef.uzgodnienie" (zapisano)="ponow()" />
        @for (k of [kluczListy()]; track k) {
          <mkp-dynamic-list
            metadaneUrl="/api/v1/ksef/uzgodnienie/metadane-listy"
            [daneUrl]="daneUrl()"
            kluczPreferencji="ksef-uzgodnienie"
            linkWiersza="/ksef/uzgodnienie"
          />
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
      margin: 8px 0;
    }
    .stan {
      font-weight: 500;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class UzgodnienieZKsef implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);

  protected readonly okres = inject(FormBuilder).nonNullable.group({ od: '', do: '' });
  /** Okres, którego dotyczą wyświetlane dane (pola formularza mogą być już zmienione). */
  protected readonly wybrany = signal({ od: '', do: '' });
  protected readonly dane = signal<UzgodnienieKsef | null>(null);
  protected readonly importSprzedazy = signal<ImportKsef | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly meta = signal<MetadaneUzgodnieniaKsef | null>(null);
  protected readonly edycja = signal(false);
  protected readonly trwa = signal(false);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladFormularza = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  private readonly odswiez = signal(0);

  protected readonly strony = computed(() => {
    const d = this.dane();
    return [
      { nazwa: $localize`Sprzedaż`, dane: d?.sprzedaz },
      { nazwa: $localize`Zakupy`, dane: d?.zakupy },
    ].flatMap((s) => (s.dane ? [{ nazwa: s.nazwa, dane: s.dane }] : []));
  });

  protected readonly daneUrl = computed(
    () => `${URL}?od=${this.wybrany().od}&do=${this.wybrany().do}`,
  );

  protected readonly kluczListy = computed(() => `${this.daneUrl()}#${this.odswiez()}`);

  protected readonly wartosci = computed(() => {
    const s = this.importSprzedazy();
    return {
      automatyczny: s?.automatyczny ?? false,
      odDnia: s?.odDnia ?? '',
      interwalMinut: s?.interwalMinut ?? 60,
    };
  });

  constructor() {
    // Domyślnie poprzedni miesiąc: to jego uzgadnia się przed wysłaniem JPK.
    const zAdresu = this.route.snapshot.paramMap.get('miesiac');
    const dzis = new Date();
    const biezacy = `${dzis.getFullYear()}-${String(dzis.getMonth() + 1).padStart(2, '0')}`;
    this.ustaw(
      zAdresu && /^\d{4}-(0[1-9]|1[0-2])$/.test(zAdresu) ? zAdresu : przesunMiesiac(biezacy, -1),
    );
  }

  async ngOnInit(): Promise<void> {
    await this.wczytaj();
  }

  protected czas(wartosc: string): string {
    return new Date(wartosc).toLocaleString('pl-PL');
  }

  protected ponow(): void {
    this.odswiez.update((n) => n + 1);
  }

  protected async pokaz(): Promise<void> {
    this.wybrany.set(this.okres.getRawValue());
    await this.wczytaj();
  }

  protected async miesiac(o: number): Promise<void> {
    this.ustaw(przesunMiesiac(this.wybrany().od.slice(0, 7), o));
    await this.wczytaj();
  }

  protected wczytaj(): Promise<void> {
    return this.wykonaj(() => this.pobierz());
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    if (a.id === 'ustaw') {
      this.bladFormularza.set(null);
      this.edycja.update((e) => !e);
      return;
    }
    await this.wykonaj(async () => {
      await firstValueFrom(
        this.http.request(a.method, a.href, {
          headers: { 'Idempotency-Key': crypto.randomUUID() },
        }),
      );
      await this.pobierz();
      this.komunikat.set(
        $localize`Pobieranie zlecone. Odśwież stronę za kilka minut, aby zobaczyć wynik.`,
      );
    });
  }

  protected async zapisz(dane: Record<string, unknown>): Promise<void> {
    this.bladFormularza.set(null);
    await this.wykonaj(
      async () => {
        await firstValueFrom(this.http.put(IMPORT, dane));
        this.edycja.set(false);
        await this.pobierz();
        this.komunikat.set($localize`Ustawienia pobierania zapisane.`);
      },
      (b) => this.bladFormularza.set(b),
    );
  }

  private ustaw(miesiac: string): void {
    const okres = dniMiesiaca(miesiac);
    this.okres.setValue(okres);
    this.wybrany.set(okres);
  }

  private async pobierz(): Promise<void> {
    const params = this.wybrany();
    this.dane.set(null);
    const [dane, stan, meta] = await Promise.all([
      firstValueFrom(this.http.get<UzgodnienieKsef>(`${URL}/podsumowanie`, { params })),
      firstValueFrom(this.http.get<OdpowiedzZAkcjami<ImportKsef>>(IMPORT)),
      firstValueFrom(this.http.get<MetadaneUzgodnieniaKsef>(`${URL}/metadane`)),
    ]);
    this.dane.set(dane);
    this.importSprzedazy.set(stan.data);
    this.akcje.set(stan._actions);
    this.meta.set(meta);
  }

  private async wykonaj(
    f: () => Promise<void>,
    blad: (b: BladZSerwera) => void = (b) => this.blad.set(b),
  ): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await f();
    } catch (err) {
      blad(mapujProblem(err, this.meta()?.importSprzedazy.map((p) => p.name) ?? []));
    } finally {
      this.trwa.set(false);
    }
  }
}

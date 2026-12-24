import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { PlikiZSerwera } from '../../core/pliki/plik-z-serwera';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { ActionBar } from '../../shared/ui/action-bar';
import { dzis } from '../rozrachunki/rozrachunki-modele';
import {
  PaczkaPrzelewow,
  PozycjaPaczki,
  URL_PACZKI,
  etykietaPoziomu,
  etykietaStanuPaczki,
} from './przelewy-modele';

/** Akcje, które na tym ekranie mają własny formularz, odnośnik albo pobieranie. */
const WLASNE = [
  'edytuj',
  'weryfikuj',
  'generuj',
  'akceptuj_ryzyko',
  'plik',
  'zrealizowana',
  'anuluj',
];

/** Paczka przelewów: wyniki sprawdzenia, akceptacja ryzyka, plik do banku, oznaczenie jako zrealizowana i anulowanie. */
@Component({
  selector: 'mkp-paczka',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    DataPipe,
    KwotaPipe,
    ActionBar,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Paczka przelewów</ng-container> {{ paczka()?.nazwa }}
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
          @for (e of bledy(); track e) {
            <p class="blad" role="alert">{{ e }}</p>
          }
        }
        @if (paczka(); as p) {
          <dl>
            <dt i18n>Stan</dt>
            <dd>{{ stan(p.stan) }}</dd>
            <dt i18n>Dzień realizacji</dt>
            <dd>{{ p.dataRealizacji | data }}</dd>
            <dt i18n>Suma</dt>
            <dd>
              <strong>{{ p.suma | kwota: 'PLN' }}</strong>
            </dd>
            @if (p.dzienWeryfikacji) {
              <dt i18n>Sprawdzono</dt>
              <dd>{{ p.dzienWeryfikacji | data }}</dd>
            }
            @if (p.nazwaPliku) {
              <dt i18n>Plik</dt>
              <dd>{{ p.nazwaPliku }}</dd>
              <dt i18n>Skrót pliku (SHA-256)</dt>
              <dd class="skrot">{{ p.skrotPliku }}</dd>
            }
            @if (p.dataZaplaty) {
              <dt i18n>Dzień zapłaty</dt>
              <dd>{{ p.dataZaplaty | data }}</dd>
            }
            @if (p.powodAnulowania) {
              <dt i18n>Powód anulowania</dt>
              <dd>{{ p.powodAnulowania }}</dd>
            }
          </dl>
          @if (p.wymagaPotwierdzenia && wlaczona('generuj')) {
            <p class="uwaga" role="note" i18n>
              Rachunek jednego z odbiorców dodano niedawno. Potwierdź numer u kontrahenta innym
              kanałem, np. telefonicznie. Program poprosi też o ponowne potwierdzenie tożsamości.
            </p>
          }
          <div class="pasek">
            @if (wlaczona('weryfikuj'); as a) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="trwa()"
                (click)="wykonaj(a, sprawdzone)"
              >
                {{ a.label }}
              </button>
            }
            @if (wlaczona('generuj'); as a) {
              <button
                mat-flat-button
                type="button"
                [disabled]="trwa()"
                (click)="wykonaj(a, gotowyPlik)"
              >
                {{ a.label }}
              </button>
            }
            @if (wlaczona('plik'); as a) {
              <button mat-flat-button type="button" [disabled]="trwa()" (click)="pobierz(a, p)">
                {{ a.label }}
              </button>
            }
            @if (wlaczona('edytuj'); as a) {
              <a mat-button [routerLink]="['/przelewy', p.id, 'edycja']">{{ a.label }}</a>
            }
            <mkp-action-bar [akcje]="pasek()" (wykonano)="odswiez()" (blad)="blad.set($event)" />
          </div>
          <h2 i18n>Przelewy</h2>
          <ol>
            @for (x of p.pozycje; track x.id) {
              <li>
                <div>
                  <strong>{{ x.odbiorca }}</strong>, {{ x.rachunekMaskowany }}:
                  <strong>{{ x.kwota | kwota: 'PLN' }}</strong>
                </div>
                <div>
                  {{ x.tytul }}
                  @if (x.mpp) {
                    <ng-container i18n>MPP, VAT</ng-container> {{ x.kwotaVat | kwota: 'PLN' }},
                    {{ x.numerDokumentu }}
                  }
                  @if (x.symbol) {
                    {{ x.symbol }}
                  }
                  @if (x.symbol && x.okres) {
                    , {{ x.okres }}
                  }
                </div>
                @if (x.rozrachunekId) {
                  <a [routerLink]="['/rozrachunki', x.rozrachunekId]" i18n>Pokaż zobowiązanie</a>
                }
                @if (x.wyniki.length > 0) {
                  <ul>
                    @for (w of x.wyniki; track w.kod) {
                      <li [class.blad]="w.poziom === 'Blad' || w.poziom === 'Blokada'">
                        {{ poziom(w.poziom) }}: {{ w.komunikat }}
                      </li>
                    }
                  </ul>
                }
                @if (x.akceptacja; as a) {
                  <p>
                    <ng-container i18n>Ryzyko zaakceptowane. Uzasadnienie:</ng-container>
                    {{ a.uzasadnienie }}
                  </p>
                }
                @if (x.doAkceptacji && wlaczona('akceptuj_ryzyko'); as a) {
                  <form class="pasek" (ngSubmit)="akceptuj(a, x)">
                    <mat-form-field appearance="outline">
                      <mat-label i18n>Dlaczego przelew jest bezpieczny</mat-label>
                      <input
                        matInput
                        maxlength="500"
                        required
                        [name]="'uzasadnienie-' + x.id"
                        [(ngModel)]="uzasadnienia[x.id]"
                      />
                    </mat-form-field>
                    <button mat-stroked-button type="submit" [disabled]="trwa()">
                      {{ a.label }}
                    </button>
                  </form>
                }
                @if (p.stan === 'Zrealizowana') {
                  <p>{{ zapis(x) }}</p>
                }
              </li>
            }
          </ol>
          @if (wlaczona('zrealizowana'); as a) {
            <section aria-labelledby="realizacja">
              <h2 id="realizacja" i18n>Bank wykonał przelewy</h2>
              <p i18n>
                Oznacz paczkę dopiero po wykonaniu przelewów w banku. Zobowiązania zostaną
                rozliczone, a wyciąg z tymi samymi przelewami nie rozliczy ich drugi raz.
              </p>
              <form class="pasek" (ngSubmit)="zrealizuj(a)">
                <mat-form-field appearance="outline">
                  <mat-label i18n>Dzień zapłaty</mat-label>
                  <input matInput type="date" name="dataZaplaty" [(ngModel)]="dataZaplaty" />
                </mat-form-field>
                <button mat-stroked-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
              </form>
            </section>
          }
          @if (wlaczona('anuluj'); as a) {
            <section aria-labelledby="anulowanie">
              <h2 id="anulowanie" i18n>Anulowanie</h2>
              @if (p.nazwaPliku) {
                <p i18n>Anuluj tylko wtedy, gdy pliku nie wgrano do banku.</p>
              }
              <form class="pasek" (ngSubmit)="anuluj(a)">
                <mat-form-field appearance="outline">
                  <mat-label i18n>Powód anulowania</mat-label>
                  <input matInput name="powod" maxlength="300" required [(ngModel)]="powod" />
                </mat-form-field>
                <button mat-stroked-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
              </form>
            </section>
          }
        }
        <a mat-button routerLink="/przelewy" i18n>Wróć do listy</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    dl {
      display: grid;
      grid-template-columns: max-content minmax(0, 1fr);
      gap: 4px 16px;
    }
    dd {
      margin: 0;
    }
    ol > li {
      padding: 8px 0;
    }
    .skrot {
      overflow-wrap: anywhere;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
    }
    .uwaga {
      border-left: 4px solid var(--mat-sys-tertiary);
      padding-left: 12px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class PaczkaEkran {
  private readonly http = inject(HttpClient);
  private readonly pliki = inject(PlikiZSerwera);

  protected readonly paczka = signal<PaczkaPrzelewow | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  /** Pozostałe akcje, np. z wtyczek. */
  protected readonly pasek = computed(() => this.akcje().filter((a) => !WLASNE.includes(a.id)));
  protected readonly bledy = computed(() => [
    ...(this.blad()?.bledyOgolne ?? []),
    ...Object.values(this.blad()?.bledyPol ?? {}).flat(),
  ]);
  protected readonly stan = etykietaStanuPaczki;
  protected readonly poziom = etykietaPoziomu;
  protected readonly sprawdzone = $localize`Sprawdzono. Wyniki są przy przelewach.`;
  protected readonly gotowyPlik = $localize`Plik gotowy. Pobierz go i wgraj w banku.`;
  protected readonly uzasadnienia: Record<string, string> = {};
  protected dataZaplaty = dzis();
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

  protected wlaczona(id: string): AkcjaZasobu | null {
    return this.akcje().find((a) => a.id === id && a.enabled) ?? null;
  }

  protected zapis(x: PozycjaPaczki): string {
    if (!x.zapisId) {
      return $localize`Nie zapisano zapłaty — rozlicz ją z wyciągu albo ręcznie.`;
    }
    return x.zapisUtworzony
      ? $localize`Zapłata zapisana.`
      : $localize`Zapłata była już zapisana, np. z wyciągu.`;
  }

  protected odswiez(): Promise<void> {
    return this.zapytaj(() => this.wczytaj());
  }

  protected wykonaj(a: AkcjaZasobu, komunikat: string, dane: unknown = {}): Promise<void> {
    return this.zapytaj(async () => {
      try {
        await firstValueFrom(
          this.http.post(a.href, dane, {
            headers: new HttpHeaders({ 'Idempotency-Key': crypto.randomUUID() }),
          }),
        );
      } catch (e) {
        await this.wczytaj(); // odmowa bywa skutkiem zmiany, której ekran jeszcze nie zna
        throw e;
      }
      await this.wczytaj();
      this.komunikat.set(komunikat);
    });
  }

  protected akceptuj(a: AkcjaZasobu, x: PozycjaPaczki): Promise<void> {
    return this.wykonaj(
      { ...a, href: a.href.replace('{pozycjaId}', x.id) },
      $localize`Ryzyko zaakceptowane.`,
      { uzasadnienie: this.uzasadnienia[x.id] ?? '' },
    );
  }

  protected zrealizuj(a: AkcjaZasobu): Promise<void> {
    return this.wykonaj(a, $localize`Paczka zrealizowana.`, {
      dataZaplaty: this.dataZaplaty || null,
    });
  }

  protected anuluj(a: AkcjaZasobu): Promise<void> {
    return this.wykonaj(a, $localize`Paczka anulowana.`, { powod: this.powod });
  }

  protected pobierz(a: AkcjaZasobu, p: PaczkaPrzelewow): Promise<void> {
    return this.zapytaj(() => this.pliki.pobierz(a.href, p.nazwaPliku ?? 'przelewy.txt'));
  }

  private async wczytaj(): Promise<void> {
    const o = await firstValueFrom(
      this.http.get<OdpowiedzZAkcjami<PaczkaPrzelewow>>(`${URL_PACZKI}/${this.id}`),
    );
    this.paczka.set(o.data);
    this.akcje.set(o._actions);
  }

  private async zapytaj(praca: () => Promise<void>): Promise<void> {
    if (this.trwa()) {
      return;
    }
    this.trwa.set(true);
    this.komunikat.set(null);
    this.blad.set(null);
    try {
      await praca();
    } catch (e) {
      this.blad.set(this.opisz(e));
    } finally {
      this.trwa.set(false);
    }
  }

  /** Odmowy paczki mają własne wyjaśnienia; ogólne „odśwież” przy 409 nie mówi, co zrobić. */
  private opisz(e: unknown): BladZSerwera {
    const b = mapujProblem(e, []);
    const tytul =
      e instanceof HttpErrorResponse ? (e.error as { title?: string } | null)?.title : null;
    return b.kod?.startsWith('przelewy.') && tytul ? { ...b, komunikat: tytul } : b;
  }
}

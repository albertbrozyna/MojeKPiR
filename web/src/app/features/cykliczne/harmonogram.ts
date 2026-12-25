import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { firstValueFrom } from 'rxjs';
import { BladZSerwera } from '../../core/ui-engine/engine';
import { AkcjaZasobu, OdpowiedzZAkcjami, StronaKursorowa } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { ActionBar } from '../../shared/ui/action-bar';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  Harmonogram,
  TerminHarmonogramu,
  URL_CYKLICZNE,
  Wystawienie,
  etykietaRytmu,
  etykietaStatusu,
  etykietaTrybu,
  etykietaWyniku,
  opiszBlad,
} from './cykliczne-modele';
import { TerminyLista } from './terminy-lista';

/** Akcje, które na tym ekranie mają własny przycisk albo sekcję. */
const WLASNE = [
  'uruchom',
  'wznow',
  'przygotuj',
  'wstrzymaj',
  'edytuj',
  'pomin',
  'wlacz_automat',
  'wylacz_automat',
  'usun',
];

/** Karta faktury cyklicznej: stan, najbliższe faktury, zgoda na automat i historia wystawień. */
@Component({
  selector: 'mkp-harmonogram',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    DataPipe,
    KwotaPipe,
    ActionBar,
    TerminyLista,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          <ng-container i18n>Faktura cykliczna</ng-container> {{ harmonogram()?.nazwa }}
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
        @if (harmonogram(); as h) {
          @if (h.powod; as p) {
            <p class="uwaga" role="note">
              @if (h.status === 'Wstrzymany') {
                <ng-container i18n>Program wstrzymał faktury:</ng-container>
              } @else {
                <ng-container i18n>Faktura jeszcze nie powstała:</ng-container>
              }
              {{ p.komunikat }}
            </p>
          }
          <dl>
            <dt i18n>Stan</dt>
            <dd>{{ status(h.status) }}</dd>
            <dt i18n>Kontrahent</dt>
            <dd>
              <a [routerLink]="['/kontrahenci', h.kontrahentId]">{{ h.kontrahentNazwa ?? '—' }}</a>
            </dd>
            <dt i18n>Powtarzanie</dt>
            <dd>
              {{ rytm(h) }}
              @if (h.dataKonca) {
                , <ng-container i18n>do</ng-container> {{ h.dataKonca | data }}
              }
            </dd>
            @if (h.nastepnaData) {
              <dt i18n>Następna faktura</dt>
              <dd>{{ h.nastepnaData | data }}</dd>
            }
            <dt i18n>Powstało faktur</dt>
            <dd>
              {{ h.wystawiono }}
              @if (h.liczbaWystawien) {
                <ng-container i18n>z {{ h.liczbaWystawien }}</ng-container>
              }
            </dd>
            <dt i18n>Co powstaje</dt>
            <dd>{{ h.wymagaPotwierdzenia ? szkic : tryb(h.tryb) }}</dd>
          </dl>
          <div class="pasek">
            @if (wlaczona('uruchom'); as a) {
              <button
                mat-flat-button
                type="button"
                [disabled]="trwa()"
                (click)="wykonaj(a, uruchomiono)"
              >
                {{ a.label }}
              </button>
            }
            @if (wlaczona('przygotuj'); as a) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="trwa()"
                (click)="wykonaj(a, przygotowano)"
              >
                {{ a.label }}
              </button>
            }
            @if (wlaczona('wstrzymaj'); as a) {
              <button
                mat-stroked-button
                type="button"
                [disabled]="trwa()"
                (click)="wykonaj(a, wstrzymano)"
              >
                {{ a.label }}
              </button>
            }
            @if (wlaczona('edytuj'); as a) {
              <a mat-button [routerLink]="['/faktury-cykliczne', h.id, 'edycja']">{{ a.label }}</a>
            }
            @if (wlaczona('usun'); as a) {
              <button mat-button type="button" [disabled]="trwa()" (click)="usun(a)">
                {{ a.label }}
              </button>
            }
            <mkp-action-bar [akcje]="pasek()" (wykonano)="odswiez()" (blad)="blad.set($event)" />
          </div>
          @if (wlaczona('wznow'); as a) {
            <form class="pasek" (ngSubmit)="wykonaj(a, wznowiono, { zalegle })">
              @if (saZalegle()) {
                <mat-checkbox name="zalegle" [(ngModel)]="zalegle" i18n>
                  Przygotuj szkice za terminy, które minęły
                </mat-checkbox>
              }
              <button mat-flat-button type="submit" [disabled]="trwa()">{{ a.label }}</button>
            </form>
          }

          <section aria-labelledby="terminy">
            <h2 id="terminy" i18n>Najbliższe faktury</h2>
            <mkp-terminy-lista
              [terminy]="terminy()"
              [pomijanie]="wlaczona('pomin') !== null"
              [trwa]="trwa()"
              (przelacz)="pomin($event)"
            />
          </section>

          @if (wlaczona('wlacz_automat') || wlaczona('wylacz_automat')) {
            <section aria-labelledby="automat">
              <h2 id="automat" i18n>Automatyczne wystawianie</h2>
              @if (h.wymagaPotwierdzenia) {
                <p class="uwaga" role="note" i18n>
                  Dane tej faktury zmieniły się od ostatniego potwierdzenia, więc powstają szkice.
                  Sprawdź najbliższe faktury i potwierdź automat ponownie.
                </p>
              }
              <p i18n>
                Program wystawi fakturę w ustalonym dniu bez pytania. Nie wyśle jej do KSeF — to
                zawsze robisz samodzielnie. Zaległe terminy i każda zmiana danych dają szkic do
                sprawdzenia.
              </p>
              @if (wlaczona('wlacz_automat'); as a) {
                <form class="pasek" (ngSubmit)="wlaczAutomat(a, h)">
                  <mat-checkbox name="wyslij" [(ngModel)]="wyslij" i18n>
                    Wyślij też fakturę e-mailem do kontrahenta
                  </mat-checkbox>
                  <button mat-stroked-button type="submit" [disabled]="trwa()">
                    {{ a.label }}
                  </button>
                </form>
              }
              @if (wlaczona('wylacz_automat'); as a) {
                <button
                  mat-stroked-button
                  type="button"
                  [disabled]="trwa()"
                  (click)="wykonaj(a, wylaczono)"
                >
                  {{ a.label }}
                </button>
              }
            </section>
          }

          <section aria-labelledby="historia">
            <h2 id="historia" i18n>Historia</h2>
            <ul>
              @for (w of historia(); track w.id) {
                <li>
                  {{ w.dataWystawienia | data }}: {{ wynik(w) }}
                  @if (w.fakturaId) {
                    ,
                    <a [routerLink]="['/faktury', w.fakturaId]">
                      @if (w.fakturaNumer) {
                        {{ w.fakturaNumer }}
                      } @else {
                        <ng-container i18n
                          >pokaż szkic z {{ w.dataWystawienia | data }}</ng-container
                        >
                      }
                    </a>
                  } @else if (w.brutto) {
                    , <ng-container i18n>szkic usunięto</ng-container>
                  }
                  @if (w.brutto) {
                    , {{ w.brutto | kwota: w.waluta ?? undefined }}
                  }
                  @if (w.uwaga) {
                    <div>{{ w.uwaga }}</div>
                  }
                </li>
              } @empty {
                <li class="puste" i18n>Żadna faktura jeszcze nie powstała.</li>
              }
            </ul>
            @if (kursor(); as k) {
              <button mat-button type="button" [disabled]="trwa()" (click)="wiecej(k)" i18n>
                Pokaż starsze
              </button>
            }
          </section>
        }
        <a mat-button routerLink="/faktury-cykliczne" i18n>Wróć do listy</a>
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
      overflow-wrap: anywhere;
    }
    ul {
      padding-left: 24px;
    }
    li {
      padding: 4px 0;
    }
    .puste {
      list-style: none;
    }
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: center;
      margin: 8px 0;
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
export class HarmonogramEkran {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly harmonogram = signal<Harmonogram | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly terminy = signal<TerminHarmonogramu[]>([]);
  protected readonly historia = signal<Wystawienie[]>([]);
  protected readonly kursor = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  /** Pozostałe akcje, np. z wtyczek. */
  protected readonly pasek = computed(() => this.akcje().filter((a) => !WLASNE.includes(a.id)));
  protected readonly saZalegle = computed(() => this.terminy().some((t) => t.zalegly));
  protected readonly status = etykietaStatusu;
  protected readonly tryb = etykietaTrybu;
  protected readonly rytm = etykietaRytmu;
  protected readonly wynik = etykietaWyniku;
  protected readonly szkic = etykietaTrybu('Szkic');
  protected readonly uruchomiono = $localize`Uruchomiono. Program przygotuje faktury w podanych dniach.`;
  protected readonly przygotowano = $localize`Szkic jest gotowy. Znajdziesz go w historii.`;
  protected readonly wstrzymano = $localize`Wstrzymano. Faktury nie powstaną, dopóki ich nie wznowisz.`;
  protected readonly wznowiono = $localize`Wznowiono.`;
  protected readonly wylaczono = $localize`Automat wyłączony. Program będzie przygotowywać szkice.`;
  protected zalegle = true;
  protected wyslij = false;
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

  protected odswiez(): Promise<void> {
    return this.zapytaj(() => this.wczytaj());
  }

  protected wykonaj(a: AkcjaZasobu, komunikat: string, dane: unknown = null): Promise<void> {
    return this.zapytaj(async () => {
      try {
        await firstValueFrom(this.http.request(a.method, a.href, { body: dane }));
      } catch (e) {
        await this.wczytaj(); // odmowa bywa skutkiem zmiany, której ekran jeszcze nie zna
        throw e;
      }
      await this.wczytaj();
      this.komunikat.set(komunikat);
    });
  }

  /** Serwer przyjmie zgodę tylko na dane, które ekran właśnie pokazuje (`odcisk`), i poprosi o potwierdzenie tożsamości. */
  protected wlaczAutomat(a: AkcjaZasobu, h: Harmonogram): Promise<void> {
    return this.wykonaj(a, $localize`Automat włączony.`, {
      tryb: this.wyslij ? 'WystawIWyslij' : 'Wystaw',
      odcisk: h.odcisk,
    });
  }

  protected pomin(t: TerminHarmonogramu): Promise<void> {
    const a = this.wlaczona('pomin');
    return a
      ? this.wykonaj(
          {
            ...a,
            href: a.href.replace('{termin}', t.termin),
            method: t.pominiety ? 'DELETE' : 'POST',
          },
          t.pominiety ? $localize`Termin przywrócony.` : $localize`Termin pominięty.`,
        )
      : Promise.resolve();
  }

  protected async usun(a: AkcjaZasobu): Promise<void> {
    if (await this.potwierdzenie.zapytaj(a.confirm ?? $localize`Usunąć fakturę cykliczną?`)) {
      await this.zapytaj(async () => {
        await firstValueFrom(this.http.delete(a.href));
        await this.router.navigate(['/faktury-cykliczne']);
      });
    }
  }

  protected wiecej(kursor: string): Promise<void> {
    return this.zapytaj(async () => {
      const s = await this.stronaHistorii({ cursor: kursor });
      this.historia.update((l) => [...l, ...s.items]);
      this.kursor.set(s.nextCursor ?? null);
    });
  }

  private stronaHistorii(
    params: Record<string, string> = {},
  ): Promise<StronaKursorowa<Wystawienie>> {
    return firstValueFrom(
      this.http.get<StronaKursorowa<Wystawienie>>(`${URL_CYKLICZNE}/${this.id}/historia`, {
        params,
      }),
    );
  }

  private async wczytaj(): Promise<void> {
    const url = `${URL_CYKLICZNE}/${this.id}`;
    const [o, terminy, historia] = await Promise.all([
      firstValueFrom(this.http.get<OdpowiedzZAkcjami<Harmonogram>>(url)),
      firstValueFrom(this.http.get<TerminHarmonogramu[]>(`${url}/terminy`)),
      this.stronaHistorii(),
    ]);
    this.harmonogram.set(o.data);
    this.akcje.set(o._actions);
    this.terminy.set(terminy);
    this.historia.set(historia.items);
    this.kursor.set(historia.nextCursor ?? null);
    this.wyslij = o.data.tryb === 'WystawIWyslij';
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
      this.blad.set(opiszBlad(e));
    } finally {
      this.trwa.set(false);
    }
  }
}

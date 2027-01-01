import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import {
  LeasingPojazdu,
  MetadanePojazdow,
  NazwaFormularza,
  PojazdKartaDane,
  PojazdyService,
  RozliczeniePojazdu,
} from '../../core/pojazdy/pojazdy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { AkcjaZasobu } from '../../core/ui-engine/models';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';
import { DostosujWidok } from '../../shared/ui/dostosuj-widok';
import { DynamicForm } from '../../shared/ui/dynamic-form';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import { EwidencjaPrzebiegu } from './ewidencja-przebiegu';
import { KorektyVat } from './korekty-vat';
import { LeasingPojazduKarta } from './leasing-pojazdu';

/** Akcja z `_actions` → formularz jej danych; akcja spoza mapy wykonuje się po potwierdzeniu. */
const FORMULARZE: Readonly<Record<string, NazwaFormularza>> = {
  edytuj: 'karta',
  sposob: 'sposob',
  'vat-26': 'vat26',
  wycofaj: 'wycofanie',
  leasing: 'leasing',
  wpis: 'przejazd',
  zamknij: 'zamkniecie',
  otworz: 'otwarcie',
};

/**
 * Karta pojazdu (10b): jak rozlicza się wydatki, sposób używania, ewidencja przebiegu i rozliczenie roku. Wszystkie formularze pochodzą
 * z metadanych (układy `pojazd.*`), a dostępne operacje — z `_actions`.
 */
@Component({
  selector: 'mkp-pojazd',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    DostosujWidok,
    DataPipe,
    DynamicForm,
    EwidencjaPrzebiegu,
    KorektyVat,
    KwotaPipe,
    LeasingPojazduKarta,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (pojazd(); as p) {
            {{ p.nazwa }}
          } @else {
            <ng-container i18n>Nowy pojazd</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (komunikat(); as k) {
          <p role="status">{{ k }}</p>
        }
        @if (blad(); as b) {
          <p class="blad" role="alert">{{ b.komunikat }}</p>
        }
        @if (pojazd(); as p) {
          <p>
            <strong>{{ p.sposobEtykieta }}</strong>
            @if (p.dataDo) {
              · <ng-container i18n>wycofany z dniem</ng-container> {{ p.dataDo | data }}
            }
          </p>
          @if (p.ostrzezenia.length > 0) {
            <ul class="blad" aria-label="Ostrzeżenia" i18n-aria-label>
              @for (o of p.ostrzezenia; track o) {
                <li>{{ o }}</li>
              }
            </ul>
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
            <a mat-button routerLink="/pojazdy" i18n>Wróć do pojazdów</a>
          </div>
        }
        @if (otwarty(); as f) {
          <section class="operacja" [attr.aria-label]="f.etykieta">
            <h2>{{ f.etykieta }}</h2>
            <mkp-dostosuj-widok [zasob]="'pojazd.' + f.nazwa" (zapisano)="przeladuj()" />
            <mkp-dynamic-form
              [pola]="f.formularz.pola"
              [uklad]="f.formularz.uklad?.uklad ?? null"
              [wartosci]="wartosci()"
              [bledySerwera]="bladOperacji()"
              [trwa]="trwa()"
              (zapisz)="wykonaj($event)"
            />
            @if (pojazd()) {
              <button mat-button type="button" (click)="zamknijFormularz()" i18n>Anuluj</button>
            } @else {
              <a mat-button routerLink="/pojazdy" i18n>Wróć do pojazdów</a>
            }
          </section>
        }
        @if (pojazd(); as p) {
          <h2 i18n>Jak rozliczasz wydatki</h2>
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Zasady rozliczania wydatków"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th scope="col" i18n>Wydatek</th>
                  <th scope="col" i18n>VAT do odliczenia</th>
                  <th scope="col" i18n>Koszt podatkowy</th>
                  <th scope="col" i18n>Podstawa</th>
                </tr>
              </thead>
              <tbody>
                @for (w of p.wydatki; track w.kod) {
                  <tr>
                    <td>{{ w.etykieta }}</td>
                    @if (w.uwaga) {
                      <td colspan="2">{{ w.uwaga }}</td>
                    } @else {
                      <td>{{ w.procentVat }}%</td>
                      <td>
                        {{ w.procentKup }}%
                        @if (w.limit) {
                          <ng-container i18n
                            >w proporcji {{ w.limit | kwota }} /
                            {{ w.wartosc | kwota }}</ng-container
                          >
                        }
                      </td>
                    }
                    <td>{{ w.podstawa }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (p.okresy.length > 0) {
            <h2 i18n>Sposób używania</h2>
            <ul>
              @for (o of p.okresy; track o.od) {
                <li>
                  <ng-container i18n>od {{ o.od | data }}:</ng-container> {{ o.sposobEtykieta }}
                  @if (o.podstawaEtykieta) {
                    ({{ o.podstawaEtykieta }})
                  }
                  @if (o.vat26) {
                    · <ng-container i18n>VAT-26 złożono {{ o.vat26 | data }}</ng-container>
                  } @else if (o.terminVat26) {
                    · <ng-container i18n>VAT-26 do {{ o.terminVat26 | data }}</ng-container>
                  }
                </li>
              }
            </ul>
          }
          <mkp-leasing-pojazdu [pojazdId]="p.id" [leasing]="leasing()" />
          <mkp-korekty-vat [pojazdId]="p.id" [wersja]="wersja()" />
          @if (p.ewidencja || p.zamkniecia.length > 0) {
            <mkp-ewidencja-przebiegu
              [pojazdId]="p.id"
              [miesiacStartowy]="miesiacEwidencji()"
              [formularz]="meta()!.przejazd"
              [edycja]="mozeWpisywac()"
              [wersja]="wersja()"
              (zmieniono)="przeladuj()"
            />
            @if (p.doZamkniecia; as z) {
              <p i18n>
                Do zamknięcia: {{ z.od | data }} – {{ z.do | data }}. Licznik według wpisów:
                {{ z.licznikWgWpisow }} km.
              </p>
            }
            @if (p.zamkniecia.length > 0) {
              <h3 i18n>Zamknięte miesiące</h3>
              <ul>
                @for (z of p.zamkniecia; track z.od) {
                  <li>
                    {{ z.od | data }} – {{ z.do | data }}: {{ z.licznikOd }}–{{ z.licznikDo }} km
                    ({{ z.km }} km)
                  </li>
                }
              </ul>
            }
          }
          <h2 i18n>Rozliczenie roku</h2>
          <label>
            <ng-container i18n>Rok</ng-container>
            <input
              type="number"
              min="2000"
              max="2200"
              [value]="rok()"
              (change)="zmienRok($any($event.target).valueAsNumber)"
            />
          </label>
          @if (rozliczenie(); as r) {
            <div
              class="przewijana"
              role="region"
              tabindex="0"
              aria-label="Wydatki i odpisy roku"
              i18n-aria-label
            >
              <table>
                <thead>
                  <tr>
                    <th scope="col" i18n>Pozycja</th>
                    <th scope="col" class="kwota" i18n>VAT odliczony</th>
                    <th scope="col" class="kwota" i18n>Kwota</th>
                    <th scope="col" class="kwota" i18n>Koszt</th>
                    <th scope="col" class="kwota" i18n>Poza kosztem</th>
                  </tr>
                </thead>
                <tbody>
                  @for (w of r.wydatki; track $index) {
                    <tr>
                      <td>
                        <a [routerLink]="['/zakupy', w.dokumentId]">{{ w.numer }}</a> ·
                        {{ w.data | data }} · {{ w.rodzaj }}
                      </td>
                      <td class="kwota">{{ w.vatOdliczony | kwota }}</td>
                      <td class="kwota">{{ w.kwota | kwota }}</td>
                      <td class="kwota">{{ w.koszt | kwota }}</td>
                      <td class="kwota">{{ w.pozaKosztem | kwota }}</td>
                    </tr>
                  }
                  @for (o of r.odpisy; track o.miesiac) {
                    <tr>
                      <td>
                        <ng-container i18n>Amortyzacja</ng-container> {{ o.miesiac }}/{{ o.rok }}
                      </td>
                      <td></td>
                      <td class="kwota">{{ o.kwota | kwota }}</td>
                      <td class="kwota">{{ o.koszt | kwota }}</td>
                      <td class="kwota">{{ o.pozaKosztem | kwota }}</td>
                    </tr>
                  }
                </tbody>
                <tfoot>
                  <tr>
                    <th scope="row" i18n>Razem</th>
                    <td class="kwota">{{ r.vatOdliczony | kwota }}</td>
                    <td class="kwota">{{ r.kwota | kwota }}</td>
                    <td class="kwota">{{ r.koszt | kwota }}</td>
                    <td class="kwota">{{ r.pozaKosztem | kwota }}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin: 8px 0;
    }
    .operacja {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 12px;
      padding: 12px 16px;
    }
    .kwota {
      text-align: right;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class Pojazd implements OnInit {
  private readonly api = inject(PojazdyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly kluczDodania = crypto.randomUUID();

  protected readonly meta = signal<MetadanePojazdow | null>(null);
  protected readonly pojazd = signal<PojazdKartaDane | null>(null);
  protected readonly akcje = signal<AkcjaZasobu[]>([]);
  protected readonly wybrana = signal<AkcjaZasobu | null>(null);
  protected readonly wartosci = signal<unknown>(null);
  protected readonly rozliczenie = signal<RozliczeniePojazdu | null>(null);
  protected readonly leasing = signal<LeasingPojazdu | null>(null);
  protected readonly rok = signal(new Date().getFullYear());
  protected readonly wersja = signal(0);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bladOperacji = signal<BladZSerwera | null>(null);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  protected readonly otwarty = computed(() => {
    const meta = this.meta();
    const akcja = this.wybrana();
    const nowy = !this.route.snapshot.paramMap.get('id');
    const nazwa = nowy ? 'karta' : akcja && FORMULARZE[akcja.id];
    return meta && nazwa
      ? { nazwa, etykieta: akcja?.label ?? $localize`Dane pojazdu`, formularz: meta[nazwa] }
      : null;
  });
  protected readonly mozeWpisywac = computed(() =>
    this.akcje().some((a) => a.id === 'wpis' && a.enabled),
  );
  /** Miesiąc do pokazania na start: pierwszy niezamknięty, a po zakończeniu ewidencji — ostatni zamknięty. */
  protected readonly miesiacEwidencji = computed(() => {
    const p = this.pojazd();
    return (p?.doZamkniecia?.od ?? p?.zamkniecia.at(-1)?.od ?? '').slice(0, 7);
  });

  async ngOnInit(): Promise<void> {
    await this.przeladuj();
  }

  protected async przeladuj(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    this.blad.set(null);
    try {
      this.meta.set(await this.api.metadane());
      if (id) {
        const odp = await this.api.karta(id);
        this.pojazd.set(odp.data);
        this.akcje.set(odp._actions);
        this.wersja.update((w) => w + 1);
        this.leasing.set(odp.data.leasing ? await this.api.leasing(id) : null);
        this.rozliczenie.set(await this.api.rozliczenie(id, this.rok()));
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async zmienRok(rok: number): Promise<void> {
    const p = this.pojazd();
    if (!p || !Number.isInteger(rok)) {
      return;
    }
    this.rok.set(rok);
    try {
      this.rozliczenie.set(await this.api.rozliczenie(p.id, rok));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async wybierz(a: AkcjaZasobu): Promise<void> {
    this.bladOperacji.set(null);
    this.komunikat.set(null);
    if (FORMULARZE[a.id]) {
      this.wartosci.set(this.poczatkowe(a.id));
      this.wybrana.set(a);
      return;
    }
    if (await this.potwierdzenie.zapytaj(a.confirm ?? a.label)) {
      this.wybrana.set(a);
      await this.wykonaj(null);
    }
  }

  protected zamknijFormularz(): void {
    this.wybrana.set(null);
  }

  protected async wykonaj(dane: Record<string, unknown> | null): Promise<void> {
    const akcja = this.wybrana();
    this.trwa.set(true);
    this.bladOperacji.set(null);
    try {
      if (!akcja) {
        const nowy = await this.api.dodaj(dane ?? {}, this.kluczDodania);
        await this.router.navigate(['/pojazdy', nowy.id]);
        return;
      }
      await this.api.wykonaj(akcja, dane);
      if (akcja.id === 'usun') {
        await this.router.navigate(['/pojazdy']);
        return;
      }
      this.wybrana.set(null);
      await this.przeladuj();
      this.komunikat.set($localize`Zapisano.`);
    } catch (err) {
      const problem = mapujProblem(err, Object.keys(dane ?? {}));
      if (this.otwarty()) {
        this.bladOperacji.set(problem);
      } else {
        this.wybrana.set(null);
        this.blad.set(problem);
      }
    } finally {
      this.trwa.set(false);
    }
  }

  private poczatkowe(akcja: string): unknown {
    const p = this.pojazd();
    if (akcja === 'edytuj') {
      return p;
    }
    if (akcja === 'leasing') {
      return this.leasing()?.umowa ?? { oplataWstepna: '0', wykup: '0', stawkaVatProc: '23' };
    }
    if (akcja === 'vat-26') {
      return { data: p?.okresy.at(-1)?.vat26 ?? '' };
    }
    if (akcja === 'zamknij' && p?.doZamkniecia) {
      const [rok, miesiac] = p.doZamkniecia.od.split('-').map(Number);
      return { rok, miesiac, licznik: p.doZamkniecia.licznikWgWpisow };
    }
    return null;
  }
}

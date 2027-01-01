import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  Injector,
  OnInit,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import {
  Historia,
  PoleKatalogu,
  PoleMeta,
  KolumnaMeta,
  UkladKolumna,
  UkladModel,
  UkladPole,
  cofnij,
  dodajSekcje,
  dodajZakladke,
  dopasujDoKatalogu,
  mozeCofnac,
  mozePonowic,
  nowaHistoria,
  normalizuj,
  ponow,
  przesunKolumne,
  przesunKolumneOJeden,
  przesunPoleOJeden,
  przesunPoleWgWidocznych,
  przesunSekcje,
  sekcjeWidoku,
  stylPola,
  ukladDomyslnyFormularza,
  ukladDomyslnyListy,
  usunSekcje,
  usunZakladke,
  ustawEtykietePola,
  ustawSekcje,
  ustawSzerokoscKolumny,
  ustawSzerokoscPola,
  ustawWidocznoscKolumny,
  ustawWidocznoscPola,
  ustawWlasciwosciKolumny,
  ustawWlasciwosciPola,
  zatwierdz,
  Wyrownanie,
  PolozenieEtykiety,
} from '../../core/uklady/uklad-model';
import {
  UkladDto,
  UkladRozwiazany,
  UkladyService,
  WersjaUkladu,
  ZakresUkladu,
} from '../../core/uklady/uklady.service';

const KROK_SZEROKOSCI_KOLUMNY = 20;

/**
 * Edytor układu interfejsu (ADR-062): działa na dowolnym formularzu/liście z metadanych. Przeciąganie (Angular CDK, MIT) ORAZ pełna obsługa
 * klawiaturą (Spacja = chwyć/upuść, strzałki = przesuń, Alt+←/→ = szerokość, Delete = ukryj, Esc = anuluj), komunikaty w `aria-live`.
 * Cała logika zmian to czyste funkcje z `uklad-model.ts`; komponent tylko je wywołuje i zapisuje wynik przez API.
 * Układ jest wyłącznie prezentacją — nie nadaje uprawnień (serwer egzekwuje authz i walidację).
 */
@Component({
  selector: 'mkp-uklad-edytor',
  imports: [CdkDropListGroup, CdkDropList, CdkDrag, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="edytor" aria-label="Edytor układu" i18n-aria-label>
      <div class="pasek" role="toolbar" aria-label="Narzędzia układu" i18n-aria-label>
        <button
          mat-stroked-button
          type="button"
          (click)="cofnijZmiane()"
          [disabled]="!moznaCofnac()"
          i18n
        >
          Cofnij
        </button>
        <button
          mat-stroked-button
          type="button"
          (click)="ponowZmiane()"
          [disabled]="!moznaPonowic()"
          i18n
        >
          Ponów
        </button>
        <label class="zakres">
          <span i18n>Zapisz jako</span>
          <select
            [value]="zakres()"
            (change)="zakres.set(zakresZ($event))"
            aria-label="Zakres układu"
          >
            <option value="ja" i18n>Mój układ</option>
            @if (mozeFirme()) {
              <option value="firma" i18n>Układ firmy</option>
            }
          </select>
        </label>
        <button
          mat-flat-button
          type="button"
          (click)="zapisz()"
          [disabled]="trwa() || !zmieniony()"
          i18n
        >
          Zapisz układ
        </button>
        <button
          mat-stroked-button
          type="button"
          (click)="przywrocDomyslny()"
          [disabled]="trwa()"
          i18n
        >
          Przywróć domyślny
        </button>
        <button
          mat-stroked-button
          type="button"
          (click)="przelaczHistorie()"
          [attr.aria-expanded]="historiaOtwarta()"
          i18n
        >
          Historia wersji
        </button>
        <button mat-button type="button" (click)="zamknij.emit()" i18n>Zamknij edytor</button>
      </div>

      <p class="sr-only" role="status" aria-live="polite">{{ komunikat() }}</p>
      @if (blad(); as b) {
        <p class="blad" role="alert">{{ b }}</p>
      }
      <p class="pomoc" id="uklad-pomoc">
        @if (karty()) {
          <ng-container i18n
            >Przeciągnij kartę myszą albo wybierz ją klawiszem Tab, naciśnij Spację, przesuń
            strzałkami i Spacją upuść (Esc anuluje). Delete ukrywa kartę, Ctrl+Z cofa.</ng-container
          >
        } @else {
          <ng-container i18n
            >Przeciągnij pole myszą albo wybierz je klawiszem Tab, naciśnij Spację, przesuń
            strzałkami i Spacją upuść (Esc anuluje). Alt+strzałka w lewo/prawo zmienia szerokość,
            Delete ukrywa pole, Ctrl+Z cofa.</ng-container
          >
        }
      </p>

      @if (historiaOtwarta()) {
        <div class="historia" role="region" aria-label="Historia wersji układu" i18n-aria-label>
          @for (w of wersje(); track w.numer) {
            <div class="wersja">
              <span>v{{ w.numer }} · {{ w.powod }} · {{ w.utworzonoO }}</span>
              <button mat-button type="button" (click)="przywrocWersje(w.numer)" i18n>
                Przywróć
              </button>
            </div>
          } @empty {
            <p i18n>Brak zapisanych wersji w tym zakresie.</p>
          }
        </div>
      }

      @if (rodzaj() === 'formularz') {
        <div class="zakladki-edytor">
          <h3 i18n>Zakładki</h3>
          @for (z of uklad().zakladki; track z.id) {
            <span class="chip">
              {{ z.etykieta }}
              <button
                type="button"
                (click)="zmien(usunZakladke(uklad(), z.id))"
                [attr.aria-label]="'Usuń zakładkę ' + z.etykieta"
              >
                ×
              </button>
            </span>
          }
          <input
            #nz
            type="text"
            maxlength="80"
            aria-label="Nazwa nowej zakładki"
            (keydown.enter)="dodajZak(nz)"
          />
          <button mat-button type="button" (click)="dodajZak(nz)" i18n>Dodaj zakładkę</button>
        </div>

        <div cdkDropListGroup class="sekcje">
          @for (s of sekcje(); track s.sekcja.id) {
            <section
              class="sekcja-ed"
              [attr.aria-label]="'Sekcja ' + (s.sekcja.etykieta ?? 'bez nazwy')"
            >
              <header>
                <h3>{{ s.sekcja.etykieta ?? 'Bez nazwy' }}</h3>
                <button
                  type="button"
                  (click)="zmien(przesunSekcje(uklad(), s.sekcja.id, -1))"
                  aria-label="Sekcja wyżej"
                >
                  ↑
                </button>
                <button
                  type="button"
                  (click)="zmien(przesunSekcje(uklad(), s.sekcja.id, 1))"
                  aria-label="Sekcja niżej"
                >
                  ↓
                </button>
                <label>
                  <span i18n>Kolumny</span>
                  <select
                    [value]="s.sekcja.kolumny"
                    (change)="zmien(ustawSekcje(uklad(), s.sekcja.id, { kolumny: liczba($event) }))"
                  >
                    @for (n of kolumnyOpcje; track n) {
                      <option [value]="n">{{ n }}</option>
                    }
                  </select>
                </label>
                @if (uklad().zakladki.length > 0) {
                  <label>
                    <span i18n>Zakładka</span>
                    <select
                      (change)="
                        zmien(ustawSekcje(uklad(), s.sekcja.id, { zakladka: tekstLubNull($event) }))
                      "
                    >
                      <option value="" [selected]="!s.sekcja.zakladka">—</option>
                      @for (z of uklad().zakladki; track z.id) {
                        <option [value]="z.id" [selected]="s.sekcja.zakladka === z.id">
                          {{ z.etykieta }}
                        </option>
                      }
                    </select>
                  </label>
                }
                <label>
                  <span i18n>Nazwa</span>
                  <input
                    type="text"
                    maxlength="80"
                    [value]="s.sekcja.etykieta ?? ''"
                    (change)="
                      zmien(ustawSekcje(uklad(), s.sekcja.id, { etykieta: tekstLubNull($event) }))
                    "
                  />
                </label>
                <button
                  type="button"
                  (click)="zmien(usunSekcje(uklad(), s.sekcja.id))"
                  [disabled]="uklad().sekcje.length <= 1"
                  i18n
                >
                  Usuń sekcję
                </button>
              </header>
              <div
                role="group"
                [attr.aria-label]="s.sekcja.etykieta || s.sekcja.id"
                cdkDropList
                cdkDropListOrientation="mixed"
                class="siatka"
                [cdkDropListData]="s.sekcja.id"
                [style.grid-template-columns]="'repeat(' + s.sekcja.kolumny + ', minmax(0, 1fr))'"
                (cdkDropListDropped)="upusc($event)"
              >
                @for (p of s.pola; track p.klucz; let i = $index) {
                  <div
                    cdkDrag
                    [cdkDragData]="p.klucz"
                    class="pole"
                    [class.chwycone]="chwycony() === p.klucz"
                    [class.wybrane]="wybrany() === p.klucz"
                    [style]="
                      stylPola(
                        { kolumna: p.kolumna, wiersz: p.wiersz, szerokosc: p.szerokosc },
                        s.sekcja.kolumny
                      )
                    "
                    tabindex="0"
                    role="button"
                    aria-roledescription="przesuwalne pole formularza"
                    aria-describedby="uklad-pomoc"
                    [attr.data-klucz]="p.klucz"
                    [attr.aria-label]="opisPola(p, s.sekcja.etykieta, i + 1, s.pola.length)"
                    (keydown)="klawisz($event, p.klucz)"
                    (click)="wybierz(p.klucz)"
                  >
                    <span class="uchwyt" aria-hidden="true">⠿</span>
                    <span class="etykieta">{{ etykietaPola(p.klucz) }}</span>
                    <small>{{ p.szerokosc ?? s.sekcja.kolumny }}/{{ s.sekcja.kolumny }}</small>
                    <span class="atrapa" aria-hidden="true"></span>
                  </div>
                }
              </div>
            </section>
          }
        </div>
        <div class="nowa-sekcja">
          <input
            #ns
            type="text"
            maxlength="80"
            aria-label="Nazwa nowej sekcji"
            (keydown.enter)="dodajSek(ns)"
          />
          <button mat-button type="button" (click)="dodajSek(ns)" i18n>Dodaj sekcję</button>
        </div>
        <div class="paleta" role="region" aria-label="Ukryte pola" i18n-aria-label>
          <h3 i18n>Ukryte pola</h3>
          @for (p of ukryte(); track p.klucz) {
            <button mat-stroked-button type="button" (click)="pokaz(p.klucz)">
              + {{ etykietaPola(p.klucz) }}
            </button>
          } @empty {
            <p i18n>Wszystkie pola są widoczne.</p>
          }
        </div>
      } @else {
        <h3 id="uklad-widoczne">
          @if (karty()) {
            <ng-container i18n>Widoczne karty</ng-container>
          } @else {
            <ng-container i18n>Widoczne kolumny</ng-container>
          }
        </h3>
        <div
          role="group"
          aria-labelledby="uklad-widoczne"
          class="kolumny"
          cdkDropList
          cdkDropListOrientation="horizontal"
          (cdkDropListDropped)="upuscKolumne($event)"
        >
          @for (k of kolumnyWidoczne(); track k.klucz; let i = $index) {
            <div
              cdkDrag
              [cdkDragData]="k.klucz"
              class="pole kolumna"
              [class.chwycone]="chwycony() === k.klucz"
              [class.wybrane]="wybrany() === k.klucz"
              tabindex="0"
              role="button"
              [attr.aria-roledescription]="opisElementu()"
              aria-describedby="uklad-pomoc"
              [attr.data-klucz]="k.klucz"
              [attr.aria-label]="
                etykietaPola(k.klucz) + ', ' + (i + 1) + ' z ' + kolumnyWidoczne().length
              "
              (keydown)="klawisz($event, k.klucz)"
              (click)="wybierz(k.klucz)"
            >
              <span class="uchwyt" aria-hidden="true">⠿</span>
              <span class="etykieta">{{ etykietaPola(k.klucz) }}</span>
              @if (k.szerokosc) {
                <small>{{ k.szerokosc }} px</small>
              }
            </div>
          }
        </div>
        <div class="paleta" role="region" aria-labelledby="uklad-ukryte">
          <h3 id="uklad-ukryte">
            @if (karty()) {
              <ng-container i18n>Ukryte karty</ng-container>
            } @else {
              <ng-container i18n>Ukryte kolumny</ng-container>
            }
          </h3>
          @for (k of kolumnyUkryte(); track k.klucz) {
            <button mat-stroked-button type="button" (click)="pokaz(k.klucz)">
              + {{ etykietaPola(k.klucz) }}
            </button>
          } @empty {
            <p>
              @if (karty()) {
                <ng-container i18n>Wszystkie karty są widoczne.</ng-container>
              } @else {
                <ng-container i18n>Wszystkie kolumny są widoczne.</ng-container>
              }
            </p>
          }
        </div>
      }

      @if (wybrany(); as klucz) {
        <div class="panel" role="group" [attr.aria-label]="'Ustawienia: ' + etykietaPola(klucz)">
          <h3>{{ etykietaPola(klucz) }}</h3>
          <label>
            <span i18n>Etykieta</span>
            <input
              type="text"
              maxlength="80"
              [value]="etykietaWlasna(klucz)"
              (change)="zmienEtykiete(klucz, $event)"
            />
          </label>
          @if (rodzaj() === 'formularz') {
            <label>
              <span i18n>Szerokość (kolumny)</span>
              <select (change)="zmien(ustawSzerokoscPola(uklad(), klucz, liczba($event)))">
                @for (n of kolumnyOpcje; track n) {
                  <option [value]="n" [selected]="(poleUkladu(klucz)?.szerokosc ?? 12) === n">
                    {{ n }}
                  </option>
                }
              </select>
            </label>
            <label>
              <span i18n>Wyrównanie</span>
              <select (change)="ustawPole(klucz, { wyrownanie: wyrownanieZ($event) })">
                <option value="" [selected]="!poleUkladu(klucz)?.wyrownanie">—</option>
                <option value="left" [selected]="poleUkladu(klucz)?.wyrownanie === 'left'" i18n>
                  Do lewej
                </option>
                <option value="center" [selected]="poleUkladu(klucz)?.wyrownanie === 'center'" i18n>
                  Środek
                </option>
                <option value="right" [selected]="poleUkladu(klucz)?.wyrownanie === 'right'" i18n>
                  Do prawej
                </option>
              </select>
            </label>
            <label>
              <span i18n>Położenie etykiety</span>
              <select (change)="ustawPole(klucz, { polozenie: polozenieZ($event) })">
                <option value="" [selected]="!poleUkladu(klucz)?.polozenie">—</option>
                <option value="top" [selected]="poleUkladu(klucz)?.polozenie === 'top'" i18n>
                  Nad polem
                </option>
                <option value="left" [selected]="poleUkladu(klucz)?.polozenie === 'left'" i18n>
                  Po lewej
                </option>
                <option value="right" [selected]="poleUkladu(klucz)?.polozenie === 'right'" i18n>
                  Po prawej
                </option>
                <option value="bottom" [selected]="poleUkladu(klucz)?.polozenie === 'bottom'" i18n>
                  Pod polem
                </option>
              </select>
            </label>
            <label>
              <span i18n>Podpowiedź</span>
              <input
                type="text"
                maxlength="300"
                [value]="poleUkladu(klucz)?.podpowiedz ?? ''"
                (change)="ustawPole(klucz, { podpowiedz: tekstLubNull($event) })"
              />
            </label>
            <label class="wiersz">
              <input
                type="checkbox"
                [checked]="poleUkladu(klucz)?.tylkoDoOdczytu === true"
                (change)="ustawPole(klucz, { tylkoDoOdczytu: zaznaczone($event) ? true : null })"
              />
              <span i18n>Tylko do odczytu (nigdy nie nadaje uprawnień do edycji)</span>
            </label>
          } @else if (!karty()) {
            <label>
              <span i18n>Szerokość (px)</span>
              <input
                type="number"
                min="40"
                max="800"
                [value]="kolumnaUkladu(klucz)?.szerokosc ?? ''"
                (change)="ustawSzerokoscKol(klucz, $event)"
              />
            </label>
            <label>
              <span i18n>Wyrównanie</span>
              <select
                (change)="
                  zmien(
                    ustawWlasciwosciKolumny(uklad(), klucz, { wyrownanie: wyrownanieZ($event) })
                  )
                "
              >
                <option value="" [selected]="!kolumnaUkladu(klucz)?.wyrownanie">—</option>
                <option value="left" [selected]="kolumnaUkladu(klucz)?.wyrownanie === 'left'" i18n>
                  Do lewej
                </option>
                <option
                  value="center"
                  [selected]="kolumnaUkladu(klucz)?.wyrownanie === 'center'"
                  i18n
                >
                  Środek
                </option>
                <option
                  value="right"
                  [selected]="kolumnaUkladu(klucz)?.wyrownanie === 'right'"
                  i18n
                >
                  Do prawej
                </option>
              </select>
            </label>
          }
          <label class="wiersz">
            <input
              type="checkbox"
              [checked]="widoczne(klucz)"
              [disabled]="!moznaUkryc(klucz)"
              (change)="przelaczWidocznosc(klucz, $event)"
            />
            <span>
              <ng-container i18n>Widoczne</ng-container>
              @if (!moznaUkryc(klucz)) {
                <small i18n> (pole wymagane — nie można ukryć)</small>
              }
            </span>
          </label>
        </div>
      }
    </section>
  `,
  styles: `
    .pasek {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      margin-bottom: 8px;
    }
    .pomoc {
      color: var(--mat-sys-on-surface-variant);
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .sekcja-ed {
      border: 1px dashed var(--mat-sys-outline);
      border-radius: 8px;
      padding: 8px;
      margin-bottom: 12px;
    }
    .sekcja-ed header {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .siatka {
      display: grid;
      gap: 8px;
      padding: 0;
      margin: 8px 0 0;
      min-height: 48px;
    }
    .pole {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 8px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 6px;
      background: var(--mat-sys-surface-container);
      cursor: grab;
      min-width: 0;
    }
    .pole:focus-visible {
      outline: 3px solid var(--mat-sys-primary);
      outline-offset: 2px;
    }
    .pole.wybrane {
      border-color: var(--mat-sys-primary);
    }
    .pole.chwycone {
      background: var(--mat-sys-primary-container);
      box-shadow: var(--mat-sys-level3, 0 2px 8px rgb(0 0 0 / 30%));
    }
    .etykieta {
      flex: 1;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .atrapa {
      flex: 2;
      height: 20px;
      border-bottom: 1px solid var(--mat-sys-outline);
    }
    .kolumny {
      display: flex;
      gap: 8px;
      padding: 0;
      overflow-x: auto;
    }
    .cdk-drag-placeholder {
      opacity: 0.4;
    }
    .panel,
    .historia,
    .paleta,
    .zakladki-edytor,
    .nowa-sekcja {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-top: 12px;
    }
    .panel {
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
      padding: 12px;
    }
    label {
      display: flex;
      flex-direction: column;
      gap: 2px;
    }
    label.wiersz,
    label.zakres {
      flex-direction: row;
      align-items: center;
      gap: 6px;
    }
    .chip {
      border: 1px solid var(--mat-sys-outline);
      border-radius: 12px;
      padding: 2px 8px;
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class UkladEdytor implements OnInit {
  private readonly uklady = inject(UkladyService);
  private readonly injector = inject(Injector);

  /** Klucz zasobu układu, np. `kontrahent.formularz`. */
  readonly zasob = input.required<string>();
  /** Pola/kolumny z metadanych (sekcje i kolejność domyślna), gdy zasób nie ma jeszcze zapisanego układu. */
  readonly domyslnePola = input<PoleMeta[]>([]);
  readonly domyslneKolumny = input<KolumnaMeta[]>([]);
  /** Układ kart pulpitu: bez szerokości i wyrównania. */
  readonly karty = input(false);
  protected readonly opisElementu = computed(() =>
    this.karty() ? $localize`przesuwalna karta` : $localize`przesuwalna kolumna listy`,
  );

  readonly zapisano = output<void>();
  readonly zamknij = output<void>();

  protected readonly kolumnyOpcje = [1, 2, 3, 4, 6, 8, 12];
  protected readonly rodzaj = signal<'formularz' | 'lista'>('formularz');
  protected readonly katalog = signal<PoleKatalogu[]>([]);
  protected readonly historia = signal<Historia<UkladModel>>(nowaHistoria(normalizuj(null)));
  protected readonly uklad = computed(() => this.historia().teraz);
  protected readonly zapisanyJson = signal('');
  protected readonly wybrany = signal<string | null>(null);
  protected readonly chwycony = signal<string | null>(null);
  protected readonly komunikat = signal('');
  protected readonly blad = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly zakres = signal<ZakresUkladu>('ja');
  protected readonly mozeFirme = signal(false);
  protected readonly historiaOtwarta = signal(false);
  protected readonly wersje = signal<WersjaUkladu[]>([]);

  private przedChwytem: UkladModel | null = null;
  private rozwiazany: UkladRozwiazany | null = null;

  protected readonly sekcje = computed(() => sekcjeWidoku(this.uklad(), true));
  protected readonly moznaCofnac = computed(() => mozeCofnac(this.historia()));
  protected readonly moznaPonowic = computed(() => mozePonowic(this.historia()));
  protected readonly zmieniony = computed(
    () => JSON.stringify(this.uklad()) !== this.zapisanyJson(),
  );
  protected readonly ukryte = computed(() => this.uklad().pola.filter((p) => !p.widoczne));
  protected readonly kolumnyPosortowane = computed(() =>
    [...this.uklad().kolumny].sort((a, b) => a.kolejnosc - b.kolejnosc),
  );
  protected readonly kolumnyWidoczne = computed(() =>
    this.kolumnyPosortowane().filter((k) => k.widoczna),
  );
  protected readonly kolumnyUkryte = computed(() =>
    this.kolumnyPosortowane().filter((k) => !k.widoczna),
  );

  // Operacje czyste udostępnione szablonowi.
  protected readonly stylPola = stylPola;
  protected readonly usunZakladke = usunZakladke;
  protected readonly przesunSekcje = przesunSekcje;
  protected readonly ustawSekcje = ustawSekcje;
  protected readonly usunSekcje = usunSekcje;
  protected readonly ustawSzerokoscPola = ustawSzerokoscPola;
  protected readonly ustawWlasciwosciKolumny = ustawWlasciwosciKolumny;

  async ngOnInit(): Promise<void> {
    try {
      const [r, uprawnienia] = await Promise.all([
        this.uklady.rozwiaz(this.zasob()),
        this.uklady.uprawnienia().catch(() => [] as string[]),
      ]);
      this.rozwiazany = r;
      this.rodzaj.set(r.rodzaj);
      this.katalog.set(r.pola);
      this.mozeFirme.set(uprawnienia.includes('uklady.firma'));
      const baza = r.uklad ? normalizuj(r.uklad.uklad) : this.bazowy(r);
      const poczatkowy = dopasujDoKatalogu(baza, r.pola, r.rodzaj === 'lista');
      this.historia.set(nowaHistoria(poczatkowy));
      this.zapisanyJson.set(JSON.stringify(poczatkowy));
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    }
  }

  private bazowy(r: UkladRozwiazany): UkladModel {
    if (r.rodzaj === 'lista') {
      const kolumny = this.domyslneKolumny();
      return ukladDomyslnyListy(
        kolumny.length > 0 ? kolumny : r.pola.map((p, i) => ({ name: p.klucz, order: i * 10 })),
      );
    }
    const pola = this.domyslnePola();
    return ukladDomyslnyFormularza(
      pola.length > 0
        ? pola
        : r.pola.map((p, i) => ({
            name: p.klucz,
            label: p.etykieta,
            section: null,
            order: i * 10,
          })),
    );
  }

  // ----- stan i zmiany -----

  protected zmien(nowy: UkladModel): void {
    this.historia.update((h) => zatwierdz(h, nowy));
  }

  protected cofnijZmiane(): void {
    this.historia.update(cofnij);
    this.oglos('Cofnięto ostatnią zmianę.');
  }

  protected ponowZmiane(): void {
    this.historia.update(ponow);
    this.oglos('Ponowiono zmianę.');
  }

  protected wybierz(klucz: string): void {
    this.wybrany.set(klucz);
  }

  protected pokaz(klucz: string): void {
    this.zmien(
      this.rodzaj() === 'lista'
        ? ustawWidocznoscKolumny(this.uklad(), klucz, true)
        : ustawWidocznoscPola(this.uklad(), klucz, true, this.katalog()),
    );
    this.oglos(`Pole ${this.etykietaPola(klucz)} jest znów widoczne.`);
  }

  protected ustawPole(
    klucz: string,
    zmiany: Partial<Pick<UkladPole, 'wyrownanie' | 'polozenie' | 'tylkoDoOdczytu' | 'podpowiedz'>>,
  ): void {
    this.zmien(ustawWlasciwosciPola(this.uklad(), klucz, zmiany));
  }

  protected zmienEtykiete(klucz: string, e: Event): void {
    const tekst = (e.target as HTMLInputElement).value;
    // Etykiety to czysty tekst — serwer odrzuca < > i znaki sterujące; blokujemy to też lokalnie (UX), renderowanie i tak escapuje.
    if (
      tekst.includes('<') ||
      tekst.includes('>') ||
      [...tekst].some((z) => z.charCodeAt(0) < 32)
    ) {
      this.blad.set('Etykieta nie może zawierać znaków < > ani znaków sterujących.');
      return;
    }
    this.blad.set(null);
    if (this.rodzaj() === 'lista') {
      this.zmien(
        ustawWlasciwosciKolumny(this.uklad(), klucz, {
          etykieta: tekst.trim() === '' ? null : tekst.trim(),
        }),
      );
    } else {
      this.zmien(ustawEtykietePola(this.uklad(), klucz, tekst));
    }
  }

  protected ustawSzerokoscKol(klucz: string, e: Event): void {
    const v = (e.target as HTMLInputElement).value;
    this.zmien(ustawSzerokoscKolumny(this.uklad(), klucz, v === '' ? null : Number(v)));
  }

  protected przelaczWidocznosc(klucz: string, e: Event): void {
    const widoczne = (e.target as HTMLInputElement).checked;
    this.zmien(
      this.rodzaj() === 'lista'
        ? ustawWidocznoscKolumny(this.uklad(), klucz, widoczne)
        : ustawWidocznoscPola(this.uklad(), klucz, widoczne, this.katalog()),
    );
  }

  protected dodajSek(input: HTMLInputElement): void {
    if (input.value.trim() !== '' && !/[<>]/.test(input.value)) {
      this.zmien(dodajSekcje(this.uklad(), input.value));
      input.value = '';
    }
  }

  protected dodajZak(input: HTMLInputElement): void {
    if (input.value.trim() !== '' && !/[<>]/.test(input.value)) {
      this.zmien(dodajZakladke(this.uklad(), input.value));
      input.value = '';
    }
  }

  // ----- przeciąganie -----

  protected upusc(e: CdkDragDrop<string>): void {
    const klucz = String(e.item.data);
    this.zmien(przesunPoleWgWidocznych(this.uklad(), klucz, e.container.data, e.currentIndex));
    this.ogloscPozycje(klucz);
  }

  protected upuscKolumne(e: CdkDragDrop<unknown>): void {
    const klucz = String(e.item.data);
    const widoczne = this.kolumnyWidoczne().filter((k) => k.klucz !== klucz);
    const odniesienie = widoczne[Math.min(e.currentIndex, widoczne.length)];
    const wszystkie = this.kolumnyPosortowane().filter((k) => k.klucz !== klucz);
    this.zmien(
      przesunKolumne(
        this.uklad(),
        klucz,
        odniesienie ? wszystkie.findIndex((k) => k.klucz === odniesienie.klucz) : wszystkie.length,
      ),
    );
    this.ogloscPozycje(klucz);
  }

  // ----- klawiatura -----

  protected klawisz(e: KeyboardEvent, klucz: string): void {
    const lista = this.rodzaj() === 'lista';
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') {
      e.preventDefault();
      if (e.shiftKey) {
        this.ponowZmiane();
      } else {
        this.cofnijZmiane();
      }
      return;
    }
    if (e.altKey && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
      if (this.karty()) {
        return;
      }
      e.preventDefault();
      const krok = e.key === 'ArrowRight' ? 1 : -1;
      if (lista) {
        const k = this.kolumnaUkladu(klucz);
        this.zmien(
          ustawSzerokoscKolumny(
            this.uklad(),
            klucz,
            (k?.szerokosc ?? 120) + krok * KROK_SZEROKOSCI_KOLUMNY,
          ),
        );
        this.oglos(
          `Szerokość kolumny ${this.etykietaPola(klucz)}: ${this.kolumnaUkladu(klucz)?.szerokosc} px.`,
        );
      } else {
        const biezaca = this.poleUkladu(klucz)?.szerokosc ?? 12;
        this.zmien(ustawSzerokoscPola(this.uklad(), klucz, biezaca + krok));
        this.oglos(
          `Szerokość pola ${this.etykietaPola(klucz)}: ${this.poleUkladu(klucz)?.szerokosc ?? 12} z 12 kolumn.`,
        );
      }
      return;
    }
    switch (e.key) {
      case ' ':
      case 'Enter':
        e.preventDefault();
        if (this.chwycony() === klucz) {
          this.chwycony.set(null);
          this.przedChwytem = null;
          this.oglos(`Upuszczono ${this.etykietaPola(klucz)}.`);
        } else {
          this.chwycony.set(klucz);
          this.przedChwytem = this.uklad();
          this.wybierz(klucz);
          this.oglos(
            `Chwycono ${this.etykietaPola(klucz)}. Strzałki przesuwają, Spacja upuszcza, Escape anuluje.`,
          );
        }
        break;
      case 'Escape':
        if (this.chwycony() === klucz && this.przedChwytem) {
          this.historia.update((h) => zatwierdz(h, this.przedChwytem!));
          this.chwycony.set(null);
          this.przedChwytem = null;
          this.oglos('Anulowano przesunięcie.');
          this.fokus(klucz);
        }
        break;
      case 'ArrowUp':
      case 'ArrowDown':
      case 'ArrowLeft':
      case 'ArrowRight': {
        e.preventDefault();
        const krok: -1 | 1 = e.key === 'ArrowUp' || e.key === 'ArrowLeft' ? -1 : 1;
        if (this.chwycony() === klucz) {
          this.zmien(
            lista
              ? przesunKolumneOJeden(this.uklad(), klucz, krok)
              : przesunPoleOJeden(this.uklad(), klucz, krok),
          );
          this.ogloscPozycje(klucz);
          this.fokus(klucz);
        } else {
          this.fokusSasiada(e.currentTarget as HTMLElement, krok);
        }
        break;
      }
      case 'Delete':
      case 'Backspace':
        e.preventDefault();
        if (this.moznaUkryc(klucz)) {
          this.zmien(
            lista
              ? ustawWidocznoscKolumny(this.uklad(), klucz, false)
              : ustawWidocznoscPola(this.uklad(), klucz, false, this.katalog()),
          );
          this.oglos(`Ukryto ${this.etykietaPola(klucz)}. Znajdziesz je na liście ukrytych.`);
        } else {
          this.oglos(`Pola ${this.etykietaPola(klucz)} nie można ukryć.`);
        }
        break;
      default:
        break;
    }
  }

  private fokusSasiada(el: HTMLElement, krok: -1 | 1): void {
    const rodzenstwo = Array.from(
      el.parentElement?.querySelectorAll<HTMLElement>('[data-klucz]') ?? [],
    );
    rodzenstwo[rodzenstwo.indexOf(el) + krok]?.focus();
  }

  private fokus(klucz: string): void {
    afterNextRender(
      () => document.querySelector<HTMLElement>(`[data-klucz="${CSS.escape(klucz)}"]`)?.focus(),
      { injector: this.injector },
    );
  }

  private ogloscPozycje(klucz: string): void {
    if (this.rodzaj() === 'lista') {
      const i = this.kolumnyWidoczne().findIndex((k) => k.klucz === klucz);
      this.oglos(
        `${this.etykietaPola(klucz)}: kolumna ${i + 1} z ${this.kolumnyWidoczne().length}.`,
      );
      return;
    }
    for (const s of this.sekcje()) {
      const i = s.pola.findIndex((p) => p.klucz === klucz);
      if (i >= 0) {
        this.oglos(
          `${this.etykietaPola(klucz)}: sekcja ${s.sekcja.etykieta ?? 'bez nazwy'}, pozycja ${i + 1} z ${s.pola.length}.`,
        );
        return;
      }
    }
  }

  private oglos(tekst: string): void {
    this.komunikat.set(tekst);
  }

  // ----- zapis -----

  protected async zapisz(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      const zakres = this.zakres();
      const istniejace = (await this.uklady.lista(this.zasob())).filter((u) => u.zakres === zakres);
      const cel: UkladDto | undefined = istniejace.find((u) => u.aktywny) ?? istniejace[0];
      const nazwa = zakres === 'firma' ? 'Układ firmy' : 'Mój układ';
      const zapisany = cel
        ? await this.uklady.zmien(cel.id, cel.nazwa, this.uklad(), cel.wersja)
        : await this.uklady.utworz(this.zasob(), zakres, nazwa, this.uklad(), true);
      if (cel && !zapisany.aktywny) {
        await this.uklady.aktywuj(zapisany.id);
      }
      this.zapisanyJson.set(JSON.stringify(this.uklad()));
      this.oglos('Układ zapisany.');
      this.zapisano.emit();
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async przywrocDomyslny(): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    try {
      await this.uklady.resetuj(this.zasob(), this.zakres());
      const baza = dopasujDoKatalogu(
        this.rozwiazany ? this.bazowy(this.rozwiazany) : normalizuj(null),
        this.katalog(),
        this.rodzaj() === 'lista',
      );
      this.historia.set(nowaHistoria(baza));
      this.zapisanyJson.set(JSON.stringify(baza));
      this.oglos('Przywrócono układ domyślny.');
      this.zapisano.emit();
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    } finally {
      this.trwa.set(false);
    }
  }

  protected async przelaczHistorie(): Promise<void> {
    if (this.historiaOtwarta()) {
      this.historiaOtwarta.set(false);
      return;
    }
    try {
      const cel = (await this.uklady.lista(this.zasob())).find(
        (u) => u.zakres === this.zakres() && u.aktywny,
      );
      this.wersje.set(cel ? await this.uklady.historia(cel.id) : []);
      this.historiaOtwarta.set(true);
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    }
  }

  protected async przywrocWersje(numer: number): Promise<void> {
    try {
      const cel = (await this.uklady.lista(this.zasob())).find(
        (u) => u.zakres === this.zakres() && u.aktywny,
      );
      if (!cel) {
        return;
      }
      const dto = await this.uklady.przywroc(cel.id, numer);
      const poczatkowy = dopasujDoKatalogu(
        normalizuj(dto.uklad),
        this.katalog(),
        this.rodzaj() === 'lista',
      );
      this.historia.set(nowaHistoria(poczatkowy));
      this.zapisanyJson.set(JSON.stringify(poczatkowy));
      this.historiaOtwarta.set(false);
      this.oglos(`Przywrócono wersję ${numer}.`);
      this.zapisano.emit();
    } catch (err) {
      this.blad.set(this.opisBledu(err));
    }
  }

  private opisBledu(err: unknown): string {
    if (err instanceof HttpErrorResponse) {
      if (err.status === 409) {
        return 'Układ został zmieniony w międzyczasie — odśwież edytor i spróbuj ponownie.';
      }
      if (err.status === 403) {
        return 'Brak uprawnienia do tej operacji.';
      }
      const szczegoly =
        (err.error as { errors?: Record<string, string[]>; title?: string } | null) ?? null;
      const pierwszy = szczegoly?.errors ? Object.values(szczegoly.errors)[0]?.[0] : undefined;
      return pierwszy ?? szczegoly?.title ?? 'Operacja nie powiodła się.';
    }
    return 'Operacja nie powiodła się.';
  }

  // ----- odczyt dla szablonu -----

  protected poleUkladu(klucz: string): UkladPole | undefined {
    return this.uklad().pola.find((p) => p.klucz === klucz);
  }

  protected kolumnaUkladu(klucz: string): UkladKolumna | undefined {
    return this.uklad().kolumny.find((k) => k.klucz === klucz);
  }

  protected etykietaPola(klucz: string): string {
    const wlasna =
      this.rodzaj() === 'lista'
        ? this.kolumnaUkladu(klucz)?.etykieta
        : this.poleUkladu(klucz)?.etykieta;
    return wlasna ?? this.katalog().find((k) => k.klucz === klucz)?.etykieta ?? klucz;
  }

  protected etykietaWlasna(klucz: string): string {
    return (
      (this.rodzaj() === 'lista'
        ? this.kolumnaUkladu(klucz)?.etykieta
        : this.poleUkladu(klucz)?.etykieta) ?? ''
    );
  }

  protected widoczne(klucz: string): boolean {
    return (
      (this.rodzaj() === 'lista'
        ? this.kolumnaUkladu(klucz)?.widoczna
        : this.poleUkladu(klucz)?.widoczne) ?? true
    );
  }

  protected moznaUkryc(klucz: string): boolean {
    return this.katalog().find((k) => k.klucz === klucz)?.moznaUkryc ?? true;
  }

  protected opisPola(p: UkladPole, sekcja: string | null, pozycja: number, razem: number): string {
    return `${this.etykietaPola(p.klucz)}, sekcja ${sekcja ?? 'bez nazwy'}, pozycja ${pozycja} z ${razem}, szerokość ${p.szerokosc ?? 12} z 12${this.moznaUkryc(p.klucz) ? '' : ', wymagane'}`;
  }

  protected liczba(e: Event): number {
    return Number((e.target as HTMLSelectElement).value);
  }

  protected tekstLubNull(e: Event): string | null {
    const v = (e.target as HTMLInputElement | HTMLSelectElement).value.trim();
    return v === '' ? null : v;
  }

  protected zaznaczone(e: Event): boolean {
    return (e.target as HTMLInputElement).checked;
  }

  protected zakresZ(e: Event): ZakresUkladu {
    return (e.target as HTMLSelectElement).value === 'firma' ? 'firma' : 'ja';
  }

  protected wyrownanieZ(e: Event): Wyrownanie | null {
    const v = (e.target as HTMLSelectElement).value;
    return v === 'left' || v === 'center' || v === 'right' ? v : null;
  }

  protected polozenieZ(e: Event): PolozenieEtykiety | null {
    const v = (e.target as HTMLSelectElement).value;
    return v === 'top' || v === 'left' || v === 'right' || v === 'bottom' ? v : null;
  }
}

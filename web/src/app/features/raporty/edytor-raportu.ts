import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { problemZBledu } from '../../core/auth/problem';
import {
  OperatorFiltra,
  PoleZrodla,
  PodgladRaportu,
  RaportWlasny,
  RaportyWlasneService,
  WersjaRaportu,
  ZakresRaportu,
  ZrodlaRaportow,
} from '../../core/raporty/raporty-wlasne.service';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  FiltrEdytora,
  KolumnaEdytora,
  SortowanieEdytora,
  StanEdytora,
  doDanych,
  dodajKolumne,
  nowyId,
  przesun,
  pustyStan,
  wartosciDla,
  zDanych,
  zPliku,
} from './edytor-model';
import { WynikRaportuWidok } from './wynik-raportu';

const MAKS_PLIKU = 256 * 1024;

/** Edytor własnego raportu (ADR-102): wybór źródła, kolumn, filtrów, sum i sortowania z list podanych przez serwer — bez zapytań i wyrażeń. */
@Component({
  selector: 'mkp-edytor-raportu',
  imports: [
    DatePipe,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    RouterLink,
    WynikRaportuWidok,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p><a routerLink="/raporty" i18n>Wróć do raportów</a></p>
    @let s = stan();
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title>
          @if (id()) {
            <ng-container i18n>Edycja raportu</ng-container>
          } @else {
            <ng-container i18n>Nowy raport</ng-container>
          }
        </h1>
      </mat-card-header>
      <mat-card-content>
        @if (id() && !mozna()) {
          <p role="status" i18n>
            Ten raport może zmieniać tylko osoba z uprawnieniem do raportów firmy.
          </p>
        }
        @if (zrodla(); as z) {
          <div class="pola">
            <mat-form-field appearance="outline">
              <mat-label i18n>Nazwa raportu</mat-label>
              <input
                matInput
                maxlength="100"
                required
                [ngModel]="s.nazwaPl"
                (ngModelChange)="zmien({ nazwaPl: $event })"
              />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Opis</mat-label>
              <input
                matInput
                maxlength="500"
                [ngModel]="s.opisPl"
                (ngModelChange)="zmien({ opisPl: $event })"
              />
            </mat-form-field>
            @if (!id() && z.moznaFirmowe) {
              <mat-form-field appearance="outline">
                <mat-label i18n>Dla kogo</mat-label>
                <mat-select [ngModel]="zakres()" (ngModelChange)="zakres.set($event)">
                  <mat-option value="ja" i18n>Tylko dla mnie</mat-option>
                  <mat-option value="firma" i18n>Dla całej firmy</mat-option>
                </mat-select>
              </mat-form-field>
            }
            <mat-form-field appearance="outline">
              <mat-label i18n>Dane</mat-label>
              <mat-select required [ngModel]="s.zrodlo" (ngModelChange)="zmienZrodlo($event)">
                @for (x of z.zrodla; track x.kod) {
                  <mat-option [value]="x.kod">{{ x.nazwa }}</mat-option>
                }
              </mat-select>
              <mat-hint>{{ zrodlo()?.opis }}</mat-hint>
            </mat-form-field>
            @if (zrodlo()?.maOkres) {
              <mat-form-field appearance="outline">
                <mat-label i18n>Domyślny okres</mat-label>
                <mat-select [ngModel]="s.okres" (ngModelChange)="zmien({ okres: $event })">
                  <mat-option value="" i18n>Bez ograniczenia</mat-option>
                  @for (o of z.okresy; track o.kod) {
                    <mat-option [value]="o.kod">{{ o.nazwa }}</mat-option>
                  }
                </mat-select>
              </mat-form-field>
            }
          </div>
          <details>
            <summary i18n>Nazwa i opis po angielsku</summary>
            <div class="pola">
              <mat-form-field appearance="outline">
                <mat-label i18n>Nazwa (angielski)</mat-label>
                <input
                  matInput
                  maxlength="100"
                  [ngModel]="s.nazwaEn"
                  (ngModelChange)="zmien({ nazwaEn: $event })"
                />
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label i18n>Opis (angielski)</mat-label>
                <input
                  matInput
                  maxlength="500"
                  [ngModel]="s.opisEn"
                  (ngModelChange)="zmien({ opisEn: $event })"
                />
              </mat-form-field>
            </div>
          </details>

          @if (zrodlo(); as zr) {
            <h2 i18n>Kolumny</h2>
            <p class="pomoc" i18n>
              Gdy choć jedna kolumna ma podsumowanie, pozostałe służą do grupowania.
            </p>
            <ol class="lista" aria-label="Kolumny raportu" i18n-aria-label>
              @for (k of s.kolumny; track k.id; let i = $index; let ostatnia = $last) {
                <li class="pozycja">
                  <div class="pola">
                    <mat-form-field appearance="outline" subscriptSizing="dynamic">
                      <mat-label i18n>Pole</mat-label>
                      <mat-select
                        [ngModel]="k.pole"
                        (ngModelChange)="
                          zmienKolumne(k.id, { pole: $event, funkcja: '', przedzial: '' })
                        "
                      >
                        @for (p of zr.pola; track p.klucz) {
                          <mat-option [value]="p.klucz">{{ p.etykieta }}</mat-option>
                        }
                      </mat-select>
                    </mat-form-field>
                    @if (!k.przedzial) {
                      <mat-form-field appearance="outline" subscriptSizing="dynamic">
                        <mat-label i18n>Podsumowanie</mat-label>
                        <mat-select
                          [ngModel]="k.funkcja"
                          (ngModelChange)="zmienKolumne(k.id, { funkcja: $event })"
                        >
                          <mat-option value="" i18n>Bez podsumowania</mat-option>
                          @for (f of funkcje(k.pole); track f.kod) {
                            <mat-option [value]="f.kod">{{ f.nazwa }}</mat-option>
                          }
                        </mat-select>
                      </mat-form-field>
                    }
                    @if (pole(k.pole)?.typ === 'date' && !k.funkcja) {
                      <mat-form-field appearance="outline" subscriptSizing="dynamic">
                        <mat-label i18n>Data według</mat-label>
                        <mat-select
                          [ngModel]="k.przedzial"
                          (ngModelChange)="zmienKolumne(k.id, { przedzial: $event })"
                        >
                          <mat-option value="" i18n>Dnia</mat-option>
                          @for (o of z.przedzialy; track o.kod) {
                            <mat-option [value]="o.kod">{{ o.nazwa }}</mat-option>
                          }
                        </mat-select>
                      </mat-form-field>
                    }
                  </div>
                  <details>
                    <summary i18n>Własny nagłówek</summary>
                    <div class="pola">
                      <mat-form-field appearance="outline" subscriptSizing="dynamic">
                        <mat-label i18n>Po polsku</mat-label>
                        <input
                          matInput
                          maxlength="100"
                          [ngModel]="k.pl"
                          (ngModelChange)="zmienKolumne(k.id, { pl: $event })"
                        />
                      </mat-form-field>
                      <mat-form-field appearance="outline" subscriptSizing="dynamic">
                        <mat-label i18n>Po angielsku</mat-label>
                        <input
                          matInput
                          maxlength="100"
                          [ngModel]="k.en"
                          (ngModelChange)="zmienKolumne(k.id, { en: $event })"
                        />
                      </mat-form-field>
                    </div>
                  </details>
                  <div class="przyciski">
                    <button
                      mat-button
                      type="button"
                      [disabled]="i === 0"
                      [attr.aria-label]="opisPrzycisku('wyzej', k.pole)"
                      (click)="zmien({ kolumny: przesun(s.kolumny, i, -1) })"
                      i18n
                    >
                      Wyżej
                    </button>
                    <button
                      mat-button
                      type="button"
                      [disabled]="ostatnia"
                      [attr.aria-label]="opisPrzycisku('nizej', k.pole)"
                      (click)="zmien({ kolumny: przesun(s.kolumny, i, 1) })"
                      i18n
                    >
                      Niżej
                    </button>
                    <button
                      mat-button
                      type="button"
                      [attr.aria-label]="opisPrzycisku('usun', k.pole)"
                      (click)="usunKolumne(k.id)"
                      i18n
                    >
                      Usuń
                    </button>
                  </div>
                </li>
              }
            </ol>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label i18n>Dodaj kolumnę</mat-label>
              <mat-select
                #dodaj
                [value]="null"
                (selectionChange)="dodajPole(dodaj.value); dodaj.value = null"
              >
                @for (p of zr.pola; track p.klucz) {
                  <mat-option [value]="p.klucz">{{ p.etykieta }}</mat-option>
                }
              </mat-select>
            </mat-form-field>

            <h2 i18n>Filtry</h2>
            <ul class="lista" aria-label="Filtry raportu" i18n-aria-label>
              @for (f of s.filtry; track f.id) {
                <li class="pozycja">
                  @let p = pole(f.pole);
                  @let op = operator(f);
                  <div class="pola">
                    <mat-form-field appearance="outline" subscriptSizing="dynamic">
                      <mat-label i18n>Pole</mat-label>
                      <mat-select
                        [ngModel]="f.pole"
                        (ngModelChange)="zmienPoleFiltra(f.id, $event)"
                      >
                        @for (x of zr.pola; track x.klucz) {
                          <mat-option [value]="x.klucz">{{ x.etykieta }}</mat-option>
                        }
                      </mat-select>
                    </mat-form-field>
                    <mat-form-field appearance="outline" subscriptSizing="dynamic">
                      <mat-label i18n>Warunek</mat-label>
                      <mat-select [ngModel]="f.operator" (ngModelChange)="zmienOperator(f, $event)">
                        @for (o of operatory(f.pole); track o.kod) {
                          <mat-option [value]="o.kod">{{ o.nazwa }}</mat-option>
                        }
                      </mat-select>
                    </mat-form-field>
                    @if (op && op.maksWartosci > 0 && !(p?.wrazliwe && f.pytaj)) {
                      @if (op.maksWartosci > 2 && p?.opcje) {
                        <mat-form-field appearance="outline" subscriptSizing="dynamic">
                          <mat-label i18n>Wartości</mat-label>
                          <mat-select
                            multiple
                            [ngModel]="f.wartosci"
                            (ngModelChange)="zmienFiltr(f.id, { wartosci: $event })"
                          >
                            @for (o of p?.opcje ?? []; track o.value) {
                              <mat-option [value]="o.value">{{ o.label }}</mat-option>
                            }
                          </mat-select>
                        </mat-form-field>
                      } @else if (op.maksWartosci > 2) {
                        <mat-form-field appearance="outline">
                          <mat-label i18n>Wartości</mat-label>
                          <input
                            matInput
                            [ngModel]="f.wartosci.join('; ')"
                            [ngModelOptions]="{ updateOn: 'blur' }"
                            (ngModelChange)="zmienFiltr(f.id, { wartosci: podziel($event) })"
                          />
                          <mat-hint i18n>Oddziel średnikami</mat-hint>
                        </mat-form-field>
                      } @else {
                        @for (w of f.wartosci; track $index; let i = $index) {
                          <mat-form-field appearance="outline" subscriptSizing="dynamic">
                            <mat-label>{{ etykietaWartosci(op, f, i) }}</mat-label>
                            @if (p?.typ === 'bool') {
                              <mat-select
                                [ngModel]="w"
                                (ngModelChange)="zmienWartosc(f, i, $event)"
                              >
                                <mat-option value="true" i18n>Tak</mat-option>
                                <mat-option value="false" i18n>Nie</mat-option>
                              </mat-select>
                            } @else if (p?.opcje; as opcje) {
                              <mat-select
                                [ngModel]="w"
                                (ngModelChange)="zmienWartosc(f, i, $event)"
                              >
                                @for (o of opcje; track o.value) {
                                  <mat-option [value]="o.value">{{ o.label }}</mat-option>
                                }
                              </mat-select>
                            } @else {
                              <input
                                matInput
                                maxlength="200"
                                [type]="typPola(p)"
                                step="any"
                                [ngModel]="w"
                                (ngModelChange)="zmienWartosc(f, i, $event)"
                              />
                            }
                          </mat-form-field>
                        }
                      }
                    }
                  </div>
                  @if (f.pytaj) {
                    <details>
                      <summary i18n>Własna nazwa pytania</summary>
                      <div class="pola">
                        <mat-form-field appearance="outline" subscriptSizing="dynamic">
                          <mat-label i18n>Po polsku</mat-label>
                          <input
                            matInput
                            maxlength="100"
                            [ngModel]="f.pl"
                            (ngModelChange)="zmienFiltr(f.id, { pl: $event })"
                          />
                        </mat-form-field>
                        <mat-form-field appearance="outline" subscriptSizing="dynamic">
                          <mat-label i18n>Po angielsku</mat-label>
                          <input
                            matInput
                            maxlength="100"
                            [ngModel]="f.en"
                            (ngModelChange)="zmienFiltr(f.id, { en: $event })"
                          />
                        </mat-form-field>
                      </div>
                    </details>
                  }
                  <div class="przyciski">
                    @if (op?.moznaPytac) {
                      <mat-checkbox
                        [ngModel]="f.pytaj"
                        (ngModelChange)="zmienPytanie(f, $event)"
                        i18n
                        >Pytaj przy uruchomieniu</mat-checkbox
                      >
                    }
                    <button
                      mat-button
                      type="button"
                      [attr.aria-label]="opisPrzycisku('usunFiltr', f.pole)"
                      (click)="usunFiltr(f.id)"
                      i18n
                    >
                      Usuń
                    </button>
                  </div>
                </li>
              }
            </ul>
            <button mat-stroked-button type="button" (click)="dodajFiltr()" i18n>
              Dodaj filtr
            </button>

            <h2 i18n>Kolejność i dodatki</h2>
            <ul class="lista" aria-label="Sortowanie raportu" i18n-aria-label>
              @for (x of s.sortowanie; track x.id) {
                <li class="pozycja pola">
                  <mat-form-field appearance="outline" subscriptSizing="dynamic">
                    <mat-label i18n>Sortuj według</mat-label>
                    <mat-select
                      [ngModel]="x.kolumna"
                      (ngModelChange)="zmienSortowanie(x.id, { kolumna: $event })"
                    >
                      @for (k of s.kolumny; track k.id) {
                        <mat-option [value]="k.id">{{ nazwaKolumny(k) }}</mat-option>
                      }
                    </mat-select>
                  </mat-form-field>
                  <mat-form-field appearance="outline" subscriptSizing="dynamic">
                    <mat-label i18n>Kierunek</mat-label>
                    <mat-select
                      [ngModel]="x.malejaco"
                      (ngModelChange)="zmienSortowanie(x.id, { malejaco: $event })"
                    >
                      <mat-option [value]="false" i18n>Rosnąco</mat-option>
                      <mat-option [value]="true" i18n>Malejąco</mat-option>
                    </mat-select>
                  </mat-form-field>
                  <button mat-button type="button" (click)="usunSortowanie(x.id)" i18n>
                    Usuń sortowanie
                  </button>
                </li>
              }
            </ul>
            <div class="przyciski">
              <button
                mat-stroked-button
                type="button"
                [disabled]="s.kolumny.length === 0"
                (click)="dodajSortowanie()"
                i18n
              >
                Dodaj sortowanie
              </button>
              <mat-checkbox
                [ngModel]="s.podsumowanie"
                (ngModelChange)="zmien({ podsumowanie: $event })"
                i18n
                >Wiersz „Razem”</mat-checkbox
              >
              <mat-checkbox [ngModel]="s.wykres" (ngModelChange)="zmien({ wykres: $event })" i18n
                >Wykres</mat-checkbox
              >
            </div>
          }

          @if (blad()) {
            <div class="blad" role="alert">
              <p>{{ blad() }}</p>
              @if (bledy().length > 0) {
                <ul>
                  @for (b of bledy(); track $index) {
                    <li>{{ b }}</li>
                  }
                </ul>
              }
            </div>
          }
          <p role="status">{{ komunikat() }}</p>
          <div class="przyciski">
            @if (mozna()) {
              <button
                mat-flat-button
                type="button"
                [disabled]="trwa() || !gotowy()"
                (click)="zapisz()"
                i18n
              >
                Zapisz raport
              </button>
            }
            <button
              mat-stroked-button
              type="button"
              [disabled]="trwa() || s.kolumny.length === 0"
              (click)="pokazPodglad()"
              i18n
            >
              Podgląd
            </button>
            <button
              mat-button
              type="button"
              [disabled]="s.kolumny.length === 0"
              (click)="pobierzPlik()"
              i18n
            >
              Pobierz jako plik
            </button>
            <button mat-button type="button" (click)="plik.click()" i18n>Wczytaj z pliku</button>
            <input
              #plik
              type="file"
              accept="application/json,.json"
              hidden
              (change)="wczytajPlik(plik)"
            />
            @if (raport(); as r) {
              @if (r.zakres === 'ja' && z.moznaFirmowe) {
                <button mat-button type="button" [disabled]="trwa()" (click)="udostepnij(r)" i18n>
                  Udostępnij firmie
                </button>
              }
              <button
                mat-button
                type="button"
                [attr.aria-expanded]="historia() !== null"
                (click)="przelaczHistorie(r)"
                i18n
              >
                Historia
              </button>
              @if (r.moznaZmieniac) {
                <button mat-button type="button" [disabled]="trwa()" (click)="usun(r)" i18n>
                  Usuń raport
                </button>
              }
            }
          </div>
        } @else if (blad()) {
          <p class="blad" role="alert">{{ blad() }}</p>
        }
      </mat-card-content>
    </mat-card>

    @if (historia(); as h) {
      <mat-card appearance="outlined">
        <mat-card-header><h2 mat-card-title i18n>Historia zmian</h2></mat-card-header>
        <mat-card-content>
          <ul class="lista">
            @for (w of h; track w.numer) {
              <li class="pozycja przyciski">
                <span
                  ><ng-container i18n>Wersja {{ w.numer }}</ng-container
                  >, {{ w.utworzonoO | date: 'dd.MM.yyyy HH:mm' }}, {{ w.nazwa['pl'] }}</span
                >
                @if (mozna() && w.numer !== raport()?.wersja) {
                  <button
                    mat-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="przywroc(w.numer)"
                    i18n
                  >
                    Przywróć
                  </button>
                }
              </li>
            }
          </ul>
        </mat-card-content>
      </mat-card>
    }

    @if (podglad(); as p) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <h2 mat-card-title #naglowekPodgladu tabindex="-1" i18n>Podgląd</h2>
        </mat-card-header>
        <mat-card-content>
          <mkp-wynik-raportu [wynik]="p.wynik" [podglad]="true" />
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }
    .pola {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 220px), 1fr));
      gap: 14px 16px;
      align-items: start;
    }
    .lista {
      margin: 0 0 12px;
      padding: 0;
      list-style: none;
    }
    .pozycja {
      padding: 12px 0;
      border-bottom: 1px solid var(--mkp-linia);
    }
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 4px 12px;
    }
    h2 {
      scroll-margin-top: 80px;
    }
    .pomoc {
      color: var(--mat-sys-on-surface-variant);
    }
    summary {
      padding: 8px 0;
      cursor: pointer;
    }
    details .pola {
      padding: 8px 0;
    }
    .blad {
      color: var(--mat-sys-error);
    }
  `,
})
export class EdytorRaportu implements OnInit {
  private readonly api = inject(RaportyWlasneService);
  private readonly router = inject(Router);
  private readonly trasa = inject(ActivatedRoute);
  private readonly potwierdzenie = inject(Potwierdzenie);
  private readonly naglowekPodgladu = viewChild('naglowekPodgladu', { read: ElementRef });

  protected readonly id = signal(this.trasa.snapshot.paramMap.get('id'));
  protected readonly zrodla = signal<ZrodlaRaportow | null>(null);
  protected readonly raport = signal<RaportWlasny | null>(null);
  protected readonly stan = signal<StanEdytora>(pustyStan());
  protected readonly zakres = signal<ZakresRaportu>('ja');
  protected readonly podglad = signal<PodgladRaportu | null>(null);
  protected readonly historia = signal<WersjaRaportu[] | null>(null);
  protected readonly trwa = signal(false);
  protected readonly blad = signal('');
  protected readonly bledy = signal<string[]>([]);
  protected readonly komunikat = signal('');

  // Pierwszy zapis otwiera ekran pod nowym adresem, czyli od nowa — potwierdzenie przychodzi z nawigacją.
  private readonly zapisano = this.router.currentNavigation()?.extras.state?.['zapisano'] === true;

  protected readonly mozna = computed(() => !this.id() || this.raport()?.moznaZmieniac === true);
  protected readonly zrodlo = computed(() =>
    this.zrodla()?.zrodla.find((z) => z.kod === this.stan().zrodlo),
  );
  protected readonly gotowy = computed(
    () => this.stan().nazwaPl.trim() !== '' && this.stan().kolumny.length > 0,
  );
  protected readonly przesun = przesun;

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const id = this.id();
      const [zrodla, raport] = await Promise.all([
        this.api.zrodla(),
        id ? this.api.pobierz(id) : null,
      ]);
      this.zrodla.set(zrodla);
      if (raport) {
        this.ustaw(raport);
      }
    });
    if (this.zapisano && !this.blad()) {
      this.komunikat.set($localize`Raport zapisany.`);
    }
  }

  // ---------- dane z rejestru ----------

  protected pole(klucz: string): PoleZrodla | undefined {
    return this.zrodlo()?.pola.find((p) => p.klucz === klucz);
  }

  protected funkcje(klucz: string) {
    const dozwolone = this.pole(klucz)?.funkcje ?? [];
    return (this.zrodla()?.funkcje ?? []).filter((f) => dozwolone.includes(f.kod));
  }

  protected operatory(klucz: string): OperatorFiltra[] {
    const typ = this.pole(klucz)?.typ;
    return (typ && this.zrodla()?.operatory[typ]) || [];
  }

  protected operator(f: FiltrEdytora): OperatorFiltra | undefined {
    return this.operatory(f.pole).find((o) => o.kod === f.operator);
  }

  protected typPola(p: PoleZrodla | undefined): string {
    return p?.typ === 'date' ? 'date' : p && p.typ !== 'text' ? 'number' : 'text';
  }

  protected nazwaKolumny(k: KolumnaEdytora): string {
    const nazwa = k.pl || this.pole(k.pole)?.etykieta || k.pole;
    const funkcja = this.zrodla()?.funkcje.find((f) => f.kod === k.funkcja)?.nazwa;
    return funkcja && !k.pl ? `${nazwa} (${funkcja})` : nazwa;
  }

  protected opisPrzycisku(co: 'wyzej' | 'nizej' | 'usun' | 'usunFiltr', klucz: string): string {
    const nazwa = this.pole(klucz)?.etykieta ?? klucz;
    switch (co) {
      case 'wyzej':
        return $localize`Wyżej: ${nazwa}:pole:`;
      case 'nizej':
        return $localize`Niżej: ${nazwa}:pole:`;
      case 'usun':
        return $localize`Usuń kolumnę: ${nazwa}:pole:`;
      default:
        return $localize`Usuń filtr: ${nazwa}:pole:`;
    }
  }

  protected etykietaWartosci(op: OperatorFiltra, f: FiltrEdytora, i: number): string {
    if (op.maksWartosci === 2) {
      return i === 0 ? $localize`Od` : $localize`Do`;
    }
    return f.pytaj ? $localize`Wartość domyślna` : $localize`Wartość`;
  }

  // ---------- zmiany ----------

  protected zmien(zmiana: Partial<StanEdytora>): void {
    this.stan.update((s) => ({ ...s, ...zmiana }));
    this.komunikat.set('');
  }

  protected zmienZrodlo(zrodlo: string): void {
    // Pola należą do źródła, więc inne źródło oznacza układanie od nowa.
    this.zmien({ zrodlo, kolumny: [], filtry: [], sortowanie: [], okres: '' });
    this.podglad.set(null);
  }

  protected dodajPole(klucz: string | null): void {
    const zrodlo = this.zrodlo();
    if (zrodlo && klucz) {
      this.stan.update((s) => dodajKolumne(s, zrodlo, klucz));
    }
  }

  protected zmienKolumne(id: number, zmiana: Partial<KolumnaEdytora>): void {
    this.zmien({
      kolumny: this.stan().kolumny.map((k) => (k.id === id ? { ...k, ...zmiana } : k)),
    });
  }

  protected usunKolumne(id: number): void {
    this.zmien({
      kolumny: this.stan().kolumny.filter((k) => k.id !== id),
      sortowanie: this.stan().sortowanie.filter((x) => x.kolumna !== id),
    });
  }

  protected dodajFiltr(): void {
    const pole = this.zrodlo()?.pola[0]?.klucz ?? '';
    const operator = this.operatory(pole)[0];
    this.zmien({
      filtry: [
        ...this.stan().filtry,
        {
          id: nowyId(),
          pole,
          operator: operator?.kod ?? '',
          wartosci: wartosciDla(operator, []),
          pytaj: false,
          pl: '',
          en: '',
          inne: {},
        },
      ],
    });
  }

  protected zmienFiltr(id: number, zmiana: Partial<FiltrEdytora>): void {
    this.zmien({
      filtry: this.stan().filtry.map((f) => (f.id === id ? { ...f, ...zmiana } : f)),
    });
  }

  protected zmienPoleFiltra(id: number, pole: string): void {
    const operator = this.operatory(pole)[0];
    this.zmienFiltr(id, {
      pole,
      operator: operator?.kod ?? '',
      wartosci: wartosciDla(operator, []),
      pytaj: this.pole(pole)?.wrazliwe === true,
    });
  }

  protected zmienOperator(f: FiltrEdytora, kod: string): void {
    const operator = this.operatory(f.pole).find((o) => o.kod === kod);
    this.zmienFiltr(f.id, {
      operator: kod,
      wartosci: wartosciDla(operator, f.wartosci),
      pytaj: f.pytaj && operator?.moznaPytac === true,
    });
  }

  protected zmienPytanie(f: FiltrEdytora, pytaj: boolean): void {
    // Wartości pola wrażliwego nie zapisujemy w definicji.
    const wartosci = pytaj && this.pole(f.pole)?.wrazliwe ? f.wartosci.map(() => '') : f.wartosci;
    this.zmienFiltr(f.id, { pytaj, wartosci });
  }

  protected zmienWartosc(f: FiltrEdytora, i: number, wartosc: unknown): void {
    this.zmienFiltr(f.id, {
      wartosci: f.wartosci.map((w, j) => (j === i ? String(wartosc ?? '') : w)),
    });
  }

  protected podziel = (tekst: string): string[] =>
    tekst
      .split(';')
      .map((w) => w.trim())
      .filter(Boolean);

  protected usunFiltr(id: number): void {
    this.zmien({ filtry: this.stan().filtry.filter((f) => f.id !== id) });
  }

  protected dodajSortowanie(): void {
    const kolumna = this.stan().kolumny[0]?.id;
    if (kolumna !== undefined) {
      this.zmien({
        sortowanie: [...this.stan().sortowanie, { id: nowyId(), kolumna, malejaco: false }],
      });
    }
  }

  protected zmienSortowanie(id: number, zmiana: Partial<SortowanieEdytora>): void {
    this.zmien({
      sortowanie: this.stan().sortowanie.map((x) => (x.id === id ? { ...x, ...zmiana } : x)),
    });
  }

  protected usunSortowanie(id: number): void {
    this.zmien({ sortowanie: this.stan().sortowanie.filter((x) => x.id !== id) });
  }

  // ---------- serwer ----------

  protected async pokazPodglad(): Promise<void> {
    await this.wykonaj(async () => {
      this.podglad.set(await this.api.podglad(doDanych(this.stan()).definicja));
      setTimeout(() => this.naglowekPodgladu()?.nativeElement.focus());
    });
  }

  protected async zapisz(): Promise<void> {
    await this.wykonaj(async () => {
      const [dane, raport] = [doDanych(this.stan()), this.raport()];
      if (raport) {
        this.ustaw(await this.api.zmien(raport.id, dane, raport.wersja));
      } else {
        this.ustaw(await this.api.utworz(this.zakres(), dane));
        await this.router.navigate(['/raporty', this.id(), 'edycja'], {
          replaceUrl: true,
          state: { zapisano: true },
        });
      }
      this.komunikat.set($localize`Raport zapisany.`);
      await this.odswiezHistorie();
    });
  }

  protected async udostepnij(r: RaportWlasny): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.udostepnij(r.id);
      this.komunikat.set($localize`Kopia raportu jest teraz dostępna dla całej firmy.`);
    });
  }

  protected async usun(r: RaportWlasny): Promise<void> {
    if (await this.potwierdzenie.zapytaj($localize`Usunąć raport razem z historią zmian?`)) {
      await this.wykonaj(async () => {
        await this.api.usun(r.id);
        await this.router.navigate(['/raporty']);
      });
    }
  }

  protected async przelaczHistorie(r: RaportWlasny): Promise<void> {
    if (this.historia()) {
      this.historia.set(null);
    } else {
      await this.wykonaj(async () => this.historia.set(await this.api.historia(r.id)));
    }
  }

  protected async przywroc(numer: number): Promise<void> {
    await this.wykonaj(async () => {
      const r = this.raport();
      if (r) {
        this.ustaw(await this.api.przywroc(r.id, numer));
        this.komunikat.set($localize`Przywrócono wersję ${numer}:numer:.`);
        await this.odswiezHistorie();
      }
    });
  }

  // ---------- plik ----------

  protected pobierzPlik(): void {
    const url = URL.createObjectURL(
      new Blob([JSON.stringify(doDanych(this.stan()), null, 2)], { type: 'application/json' }),
    );
    const a = document.createElement('a');
    a.href = url;
    a.download = 'raport.json';
    a.click();
    URL.revokeObjectURL(url);
  }

  protected async wczytajPlik(pole: HTMLInputElement): Promise<void> {
    const plik = pole.files?.[0];
    pole.value = '';
    if (!plik) {
      return;
    }
    const dane = plik.size <= MAKS_PLIKU ? zPliku(await plik.text()) : null;
    this.bledy.set([]);
    if (dane) {
      this.blad.set('');
      this.podglad.set(null);
      this.stan.set(zDanych(dane));
      this.komunikat.set($localize`Wczytano raport z pliku. Sprawdź go i zapisz.`);
    } else {
      this.blad.set($localize`To nie jest plik z raportem.`);
    }
  }

  private ustaw(r: RaportWlasny): void {
    this.id.set(r.id);
    this.raport.set(r);
    this.stan.set(zDanych(r));
  }

  private async odswiezHistorie(): Promise<void> {
    const r = this.raport();
    if (r && this.historia()) {
      this.historia.set(await this.api.historia(r.id));
    }
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    this.bledy.set([]);
    this.komunikat.set('');
    this.trwa.set(true);
    try {
      await akcja();
    } catch (err) {
      const problem = problemZBledu(err);
      this.bledy.set(Object.values(problem.errors ?? {}).flat());
      this.blad.set(
        problem.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (problem.detail ?? problem.title ?? $localize`Operacja nie powiodła się.`),
      );
    } finally {
      this.trwa.set(false);
    }
  }
}

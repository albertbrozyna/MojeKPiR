import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { problemZBledu } from '../../core/auth/problem';
import {
  EncjaWymiany,
  FormatWymiany,
  ImportWymiany,
  KatalogWymiany,
  OPCJE_DOMYSLNE,
  OpcjeFormatu,
  ProfilWymiany,
  RaportImportu,
  RozpoznanyPlik,
  WymianaService,
  ZadanieEksportu,
} from '../../core/wymiana/wymiana.service';

type Krok = 'wybor' | 'mapowanie' | 'podglad' | 'gotowe';

@Component({
  selector: 'mkp-wymiana',
  imports: [FormsModule, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 i18n>Wymiana danych</h1>
    @if (blad()) {
      <p role="alert" class="blad" data-testid="blad">{{ blad() }}</p>
    }
    @if (komunikat()) {
      <p role="status" data-testid="komunikat">{{ komunikat() }}</p>
    }

    <mat-card>
      <mat-card-header>
        <mat-card-title i18n>Import — krok {{ numerKroku() }} z 4</mat-card-title>
      </mat-card-header>
      <mat-card-content>
        @switch (krok()) {
          @case ('wybor') {
            <div class="siatka">
              <label
                ><span i18n>Dane do zaimportowania</span>
                <select
                  data-testid="imp-encja"
                  [ngModel]="encjaImportu()"
                  (ngModelChange)="encjaImportu.set($event)"
                >
                  @for (e of encjeImportu(); track e.kod) {
                    <option [value]="e.kod">{{ e.nazwa }}</option>
                  }
                </select>
              </label>
              <label
                ><span i18n>Format pliku</span>
                <select
                  data-testid="imp-format"
                  [ngModel]="formatImportu()"
                  (ngModelChange)="formatImportu.set($event)"
                >
                  <option value="" i18n>Wykryj automatycznie</option>
                  @for (f of formatyImportu(); track f.kod) {
                    <option [value]="f.kod">{{ f.nazwa }}</option>
                  }
                </select>
              </label>
              <label
                ><span i18n>Profil mapowania</span>
                <select
                  data-testid="imp-profil"
                  [ngModel]="profilId()"
                  (ngModelChange)="wybierzProfil($event)"
                >
                  <option value="" i18n>— bez profilu —</option>
                  @for (p of profileEncji(); track p.id) {
                    <option [value]="p.id">{{ p.nazwa }}</option>
                  }
                </select>
              </label>
              <label
                ><span i18n>Plik</span>
                <input
                  data-testid="imp-plik"
                  type="file"
                  accept=".csv,.txt,.json,.xlsx"
                  (change)="wybierzPlik($event)"
                />
              </label>
              <div class="przyciski">
                <button
                  mat-flat-button
                  type="button"
                  data-testid="rozpoznaj"
                  (click)="rozpoznaj()"
                  i18n
                >
                  Dalej: mapowanie kolumn
                </button>
              </div>
            </div>
          }
          @case ('mapowanie') {
            @if (rozpoznany(); as r) {
              <p i18n>
                Wykryto format <strong>{{ r.format }}</strong>, kolumn: {{ r.liczbaKolumn }},
                wierszy: {{ r.liczbaWierszy }}.
              </p>
              @if (r.format === 'csv') {
                <div class="siatka">
                  <label
                    ><span i18n>Separator pól</span>
                    <select
                      data-testid="opc-separator"
                      [ngModel]="opcje().separator"
                      (ngModelChange)="ustawOpcje('separator', $event)"
                    >
                      @for (s of katalog()?.limity?.separatory ?? []; track s) {
                        <option [value]="s">{{ s }}</option>
                      }
                    </select>
                  </label>
                  <label
                    ><span i18n>Kodowanie</span>
                    <select
                      data-testid="opc-kodowanie"
                      [ngModel]="opcje().kodowanie"
                      (ngModelChange)="ustawOpcje('kodowanie', $event)"
                    >
                      @for (k of katalog()?.limity?.kodowania ?? []; track k) {
                        <option [value]="k">{{ k }}</option>
                      }
                    </select>
                  </label>
                  <label
                    ><span i18n>Format daty</span>
                    <select
                      data-testid="opc-data"
                      [ngModel]="opcje().formatDaty"
                      (ngModelChange)="ustawOpcje('formatDaty', $event)"
                    >
                      @for (d of formatyDat; track d) {
                        <option [value]="d">{{ d }}</option>
                      }
                    </select>
                  </label>
                  <label
                    ><span i18n>Separator dziesiętny</span>
                    <select
                      data-testid="opc-dziesietny"
                      [ngModel]="opcje().separatorDziesietny"
                      (ngModelChange)="ustawOpcje('separatorDziesietny', $event)"
                    >
                      <option value=",">,</option>
                      <option value=".">.</option>
                    </select>
                  </label>
                </div>
              }
              <div
                class="przewijana"
                role="region"
                tabindex="0"
                aria-label="Mapowanie kolumn pliku na pola"
                i18n-aria-label
              >
                <table>
                  <caption class="sr-only" i18n>
                    Mapowanie kolumn pliku na pola
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col" i18n>Kolumna w pliku</th>
                      <th scope="col" i18n>Przykład</th>
                      <th scope="col" i18n>Pole w programie</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (n of r.naglowki; track $index) {
                      <tr data-testid="map-wiersz">
                        <td>{{ n }}</td>
                        <td>{{ r.probka[0]?.[$index] ?? '' }}</td>
                        <td>
                          <select
                            [attr.aria-label]="'Pole dla kolumny ' + n"
                            [attr.data-testid]="'map-' + n"
                            [ngModel]="mapowanie()[n] ?? ''"
                            (ngModelChange)="ustawMapowanie(n, $event)"
                          >
                            <option value="" i18n>— pomiń kolumnę —</option>
                            @for (p of encja()?.pola ?? []; track p.klucz) {
                              <option [value]="p.klucz">
                                {{ p.etykieta }}{{ p.wymagane ? ' *' : '' }}
                              </option>
                            }
                          </select>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              <div class="siatka">
                <label
                  ><span i18n>Rekordy, które już są w programie</span>
                  <select data-testid="tryb" [ngModel]="tryb()" (ngModelChange)="tryb.set($event)">
                    <option value="pomin" i18n>Pomiń</option>
                    <option value="aktualizuj" i18n>Zaktualizuj niepustymi wartościami</option>
                  </select>
                </label>
                <label
                  ><span i18n>Zapisz mapowanie jako profil</span>
                  <input
                    data-testid="profil-nazwa"
                    [ngModel]="nazwaProfilu()"
                    (ngModelChange)="nazwaProfilu.set($event)"
                  />
                </label>
              </div>
              <div class="przyciski">
                <button mat-button type="button" (click)="krok.set('wybor')" i18n>Wstecz</button>
                <button
                  mat-button
                  type="button"
                  data-testid="zapisz-profil"
                  (click)="zapiszProfil()"
                  i18n
                >
                  Zapisz profil
                </button>
                <button
                  mat-flat-button
                  type="button"
                  data-testid="podglad"
                  (click)="podglad()"
                  i18n
                >
                  Dalej: sprawdź (próbny przebieg)
                </button>
              </div>
            }
          }
          @case ('podglad') {
            @if (raport(); as r) {
              <ul data-testid="podsumowanie">
                <li i18n>Wierszy w pliku: {{ r.liczbaWierszy }}</li>
                <li i18n>Nowe: {{ r.nowe }}</li>
                <li i18n>Aktualizacje: {{ r.aktualizacje }}</li>
                <li i18n>Już są w programie: {{ r.duplikatyWBazie }}</li>
                <li i18n>Duplikaty w pliku: {{ r.duplikatyWPliku }}</li>
                <li i18n>Błędne: {{ r.bledne }}</li>
              </ul>
              @for (o of r.ostrzezenia; track o) {
                <p class="ostrzezenie" data-testid="ostrzezenie">{{ o }}</p>
              }
              @if (r.bledy.length > 0) {
                <div
                  class="przewijana"
                  role="region"
                  tabindex="0"
                  aria-label="Błędy w wierszach"
                  i18n-aria-label
                >
                  <table>
                    <caption i18n>
                      Błędy w wierszach{{
                        r.bledyObciete ? ' (lista skrócona)' : ''
                      }}
                    </caption>
                    <thead>
                      <tr>
                        <th scope="col" i18n>Wiersz</th>
                        <th scope="col" i18n>Pole</th>
                        <th scope="col" i18n>Problem</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (b of r.bledy; track $index) {
                        <tr data-testid="blad-wiersza">
                          <td>{{ b.wiersz }}</td>
                          <td>{{ b.pole ?? '' }}</td>
                          <td>{{ b.komunikat }}</td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
                <label class="wiersz"
                  ><input
                    type="checkbox"
                    data-testid="pomin-bledne"
                    [ngModel]="pominBledne()"
                    (ngModelChange)="pominBledne.set($event)"
                  />
                  <span i18n>Zatwierdź mimo błędów (błędne wiersze zostaną pominięte)</span></label
                >
              }
              <div class="przyciski">
                <button mat-button type="button" (click)="krok.set('mapowanie')" i18n>
                  Wstecz
                </button>
                <button
                  mat-flat-button
                  type="button"
                  data-testid="zatwierdz"
                  [disabled]="!(r.moznaZatwierdzic || (pominBledne() && r.bledne > 0))"
                  (click)="zatwierdz()"
                  i18n
                >
                  Zaimportuj
                </button>
              </div>
            }
          }
          @case ('gotowe') {
            <p data-testid="wynik">{{ komunikat() }}</p>
            <button mat-button type="button" data-testid="od-nowa" (click)="odNowa()" i18n>
              Kolejny import
            </button>
          }
        }
      </mat-card-content>
    </mat-card>

    <mat-card>
      <mat-card-header><mat-card-title i18n>Historia importów</mat-card-title></mat-card-header>
      <mat-card-content>
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Historia importów"
          i18n-aria-label
        >
          <table>
            <caption class="sr-only" i18n>
              Historia importów
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Plik</th>
                <th scope="col" i18n>Dane</th>
                <th scope="col" i18n>Utworzono</th>
                <th scope="col" i18n>Zaktualizowano</th>
                <th scope="col" i18n>Pominięto</th>
              </tr>
            </thead>
            <tbody>
              @for (i of importy(); track i.id) {
                <tr data-testid="import">
                  <td>{{ i.nazwaPliku }}</td>
                  <td>{{ i.encja }}</td>
                  <td>{{ i.utworzono }}</td>
                  <td>{{ i.zaktualizowano }}</td>
                  <td>{{ i.pominieto }}</td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5" i18n>Brak importów.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card-content>
    </mat-card>

    <mat-card>
      <mat-card-header><mat-card-title i18n>Eksport</mat-card-title></mat-card-header>
      <mat-card-content class="siatka">
        <label
          ><span i18n>Dane do wyeksportowania</span>
          <select
            data-testid="eks-encja"
            [ngModel]="encjaEksportu()"
            (ngModelChange)="encjaEksportu.set($event)"
          >
            @for (e of encjeEksportu(); track e.kod) {
              <option [value]="e.kod">{{ e.nazwa }}</option>
            }
          </select>
        </label>
        <label
          ><span i18n>Format</span>
          <select
            data-testid="eks-format"
            [ngModel]="formatEksportu()"
            (ngModelChange)="formatEksportu.set($event)"
          >
            @for (f of formatyEksportu(); track f.kod) {
              <option [value]="f.kod">{{ f.nazwa }}</option>
            }
          </select>
        </label>
        <label
          ><span i18n>Szukaj (filtr)</span>
          <input data-testid="eks-q" [ngModel]="filtrQ()" (ngModelChange)="filtrQ.set($event)" />
        </label>
        <div class="przyciski">
          <button mat-flat-button type="button" data-testid="eksportuj" (click)="eksportuj()" i18n>
            Pobierz plik
          </button>
          <button mat-button type="button" data-testid="zlec" (click)="zlec()" i18n>
            Zleć eksport w tle (duże zbiory)
          </button>
          <button
            mat-button
            type="button"
            data-testid="odswiez-zadania"
            (click)="odswiezZadania()"
            i18n
          >
            Odśwież zadania
          </button>
        </div>
        <table class="pelna">
          <caption class="sr-only" i18n>
            Zadania eksportu
          </caption>
          <thead>
            <tr>
              <th scope="col" i18n>Dane</th>
              <th scope="col" i18n>Format</th>
              <th scope="col" i18n>Stan</th>
              <th scope="col" i18n>Akcje</th>
            </tr>
          </thead>
          <tbody>
            @for (z of zadania(); track z.id) {
              <tr data-testid="zadanie">
                <td>{{ z.encja }}</td>
                <td>{{ z.format }}</td>
                <td>{{ z.status }}{{ z.blad ? ': ' + z.blad : '' }}</td>
                <td>
                  @if (z.status === 'gotowy') {
                    <button
                      mat-button
                      type="button"
                      data-testid="pobierz-zadanie"
                      (click)="pobierzZadanie(z)"
                      i18n
                    >
                      Pobierz
                    </button>
                  }
                  <button
                    mat-button
                    type="button"
                    data-testid="usun-zadanie"
                    (click)="usunZadanie(z)"
                    i18n
                  >
                    Usuń
                  </button>
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="4" i18n>Brak zadań eksportu.</td>
              </tr>
            }
          </tbody>
        </table>
      </mat-card-content>
    </mat-card>
  `,
  styles:
    ':host { display: flex; flex-direction: column; gap: 16px; } .przewijana { overflow-x: auto; } .siatka { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; } label { display: flex; flex-direction: column; gap: 4px; } label.wiersz { flex-direction: row; align-items: center; } table { width: 100%; border-collapse: collapse; } th, td { text-align: left; padding: 4px 8px; } .ostrzezenie, .blad { color: var(--mat-sys-error); } .przyciski { grid-column: 1 / -1; display: flex; gap: 8px; flex-wrap: wrap; } .pelna { grid-column: 1 / -1; } .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }',
})
export class Wymiana implements OnInit {
  private readonly api = inject(WymianaService);

  protected readonly formatyDat = [
    'yyyy-MM-dd',
    'dd.MM.yyyy',
    'dd-MM-yyyy',
    'yyyyMMdd',
    'dd/MM/yyyy',
  ];

  protected readonly katalog = signal<KatalogWymiany | null>(null);
  protected readonly profile = signal<ProfilWymiany[]>([]);
  protected readonly importy = signal<ImportWymiany[]>([]);
  protected readonly zadania = signal<ZadanieEksportu[]>([]);
  protected readonly krok = signal<Krok>('wybor');
  protected readonly encjaImportu = signal('');
  protected readonly formatImportu = signal('');
  protected readonly profilId = signal('');
  protected readonly rozpoznany = signal<RozpoznanyPlik | null>(null);
  protected readonly raport = signal<RaportImportu | null>(null);
  protected readonly opcje = signal<OpcjeFormatu>({ ...OPCJE_DOMYSLNE });
  protected readonly mapowanie = signal<Record<string, string>>({});
  protected readonly tryb = signal('pomin');
  protected readonly nazwaProfilu = signal('');
  protected readonly pominBledne = signal(false);
  protected readonly komunikat = signal('');
  protected readonly blad = signal('');
  protected readonly encjaEksportu = signal('');
  protected readonly formatEksportu = signal('csv');
  protected readonly filtrQ = signal('');

  protected readonly encjeImportu = computed(() =>
    (this.katalog()?.encje ?? []).filter((e) => e.import),
  );
  protected readonly encjeEksportu = computed(() =>
    (this.katalog()?.encje ?? []).filter((e) => e.eksport),
  );
  protected readonly formatyImportu = computed<FormatWymiany[]>(() =>
    (this.katalog()?.formaty ?? []).filter((f) => f.odczyt),
  );
  protected readonly formatyEksportu = computed<FormatWymiany[]>(() =>
    (this.katalog()?.formaty ?? []).filter((f) => f.zapis),
  );
  protected readonly encja = computed<EncjaWymiany | undefined>(() =>
    (this.katalog()?.encje ?? []).find((e) => e.kod === this.encjaImportu()),
  );
  protected readonly profileEncji = computed(() =>
    this.profile().filter((p) => p.encja === this.encjaImportu()),
  );
  protected readonly numerKroku = computed(
    () => ({ wybor: 1, mapowanie: 2, podglad: 3, gotowe: 4 })[this.krok()],
  );

  private plik: File | null = null;
  private kluczIdempotencji = crypto.randomUUID();

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const [katalog, profile] = await Promise.all([this.api.katalog(), this.api.profile()]);
      this.katalog.set(katalog);
      this.profile.set(profile);
      this.encjaImportu.set(katalog.encje.find((e) => e.import)?.kod ?? '');
      this.encjaEksportu.set(katalog.encje.find((e) => e.eksport)?.kod ?? '');
      this.formatEksportu.set(katalog.formaty.find((f) => f.zapis)?.kod ?? 'csv');
      await this.odswiezHistorie();
    });
  }

  protected wybierzPlik(e: Event): void {
    this.plik = (e.target as HTMLInputElement).files?.[0] ?? null;
  }

  protected wybierzProfil(id: string): void {
    this.profilId.set(id);
    const p = this.profile().find((x) => x.id === id);
    if (p) {
      this.formatImportu.set(p.format);
      this.opcje.set({ ...p.opcje });
      this.mapowanie.set({ ...p.mapowanie });
      this.nazwaProfilu.set(p.nazwa);
    }
  }

  protected ustawOpcje<K extends keyof OpcjeFormatu>(k: K, v: OpcjeFormatu[K]): void {
    this.opcje.update((o) => ({ ...o, [k]: v }));
  }

  protected ustawMapowanie(kolumna: string, pole: string): void {
    this.mapowanie.update((m) => {
      const kopia = { ...m };
      if (pole) kopia[kolumna] = pole;
      else delete kopia[kolumna];
      return kopia;
    });
  }

  private dane(): Parameters<WymianaService['podglad']>[0] | null {
    if (!this.encjaImportu() || !this.plik) {
      this.blad.set($localize`Wybierz rodzaj danych i plik.`);
      return null;
    }
    return {
      encja: this.encjaImportu(),
      format: this.formatImportu() || null,
      plik: this.plik,
      profilId: this.profilId() || null,
      opcje: this.rozpoznany()?.format === 'csv' || this.profilId() ? this.opcje() : null,
      mapowanie: this.mapowanie(),
      tryb: this.tryb(),
      pominBledne: this.pominBledne(),
    };
  }

  protected async rozpoznaj(): Promise<void> {
    await this.wykonaj(async () => {
      const d = this.dane();
      if (!d) return;
      const r = await this.api.rozpoznaj({ ...d, mapowanie: null });
      this.rozpoznany.set(r);
      this.mapowanie.set(
        Object.keys(this.mapowanie()).length > 0 && this.profilId()
          ? this.mapowanie()
          : { ...r.sugerowaneMapowanie },
      );
      this.raport.set(null);
      this.pominBledne.set(false);
      this.kluczIdempotencji = crypto.randomUUID();
      this.krok.set('mapowanie');
    });
  }

  protected async podglad(): Promise<void> {
    await this.wykonaj(async () => {
      const d = this.dane();
      if (!d) return;
      this.raport.set(await this.api.podglad(d));
      this.krok.set('podglad');
    });
  }

  protected async zatwierdz(): Promise<void> {
    await this.wykonaj(async () => {
      const d = this.dane();
      if (!d) return;
      const w = await this.api.zatwierdz(d, this.kluczIdempotencji);
      this.komunikat.set(
        w.powtorzony
          ? $localize`Ten plik był już zaimportowany — nic nie zmieniono.`
          : $localize`Zaimportowano: nowych ${w.import.utworzono}, zaktualizowanych ${w.import.zaktualizowano}, pominiętych ${w.import.pominieto}.`,
      );
      this.krok.set('gotowe');
      await this.odswiezHistorie();
    });
  }

  protected async zapiszProfil(): Promise<void> {
    await this.wykonaj(async () => {
      const nazwa = this.nazwaProfilu().trim();
      if (!nazwa) {
        this.blad.set($localize`Podaj nazwę profilu.`);
        return;
      }
      const istniejacy = this.profileEncji().find((p) => p.nazwa === nazwa);
      const format = this.rozpoznany()?.format ?? this.formatImportu();
      const zapisany = await this.api.zapiszProfil(
        {
          nazwa,
          encja: this.encjaImportu(),
          format,
          opcje: this.opcje(),
          mapowanie: this.mapowanie(),
        },
        istniejacy?.id,
      );
      this.profile.set(await this.api.profile());
      this.profilId.set(zapisany.id);
      this.komunikat.set($localize`Zapisano profil.`);
    });
  }

  protected odNowa(): void {
    this.krok.set('wybor');
    this.rozpoznany.set(null);
    this.raport.set(null);
    this.mapowanie.set({});
    this.profilId.set('');
    this.plik = null;
    this.komunikat.set('');
  }

  private kryteria() {
    const q = this.filtrQ().trim();
    return {
      encja: this.encjaEksportu(),
      format: this.formatEksportu(),
      filtry: q ? { q } : null,
    };
  }

  protected async eksportuj(): Promise<void> {
    await this.wykonaj(async () => {
      const r = await this.api.eksport(this.kryteria());
      this.zapiszPlik(r.body, r.headers.get('content-disposition'), 'eksport');
    });
  }

  protected async zlec(): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.zlecEksport(this.kryteria());
      await this.odswiezZadania();
      this.komunikat.set($localize`Zlecono eksport — odśwież listę zadań, aby pobrać plik.`);
    });
  }

  protected async odswiezZadania(): Promise<void> {
    await this.wykonaj(async () => this.zadania.set((await this.api.zadania()).items));
  }

  protected async pobierzZadanie(z: ZadanieEksportu): Promise<void> {
    await this.wykonaj(async () => {
      const r = await this.api.plikZadania(z.id);
      this.zapiszPlik(r.body, r.headers.get('content-disposition'), z.nazwaPliku ?? 'eksport');
    });
  }

  protected async usunZadanie(z: ZadanieEksportu): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.usunZadanie(z.id);
      this.zadania.set((await this.api.zadania()).items);
    });
  }

  private zapiszPlik(blob: Blob | null, naglowek: string | null, domyslna: string): void {
    if (!blob) return;
    const nazwa = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(naglowek ?? '')?.[1] ?? domyslna;
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = decodeURIComponent(nazwa);
    a.click();
    URL.revokeObjectURL(url);
  }

  private async odswiezHistorie(): Promise<void> {
    const [importy, zadania] = await Promise.all([this.api.importy(), this.api.zadania()]);
    this.importy.set(importy.items);
    this.zadania.set(zadania.items);
  }

  private async wykonaj(akcja: () => Promise<unknown>): Promise<void> {
    this.blad.set('');
    this.komunikat.set('');
    try {
      await akcja();
    } catch (err) {
      const p = problemZBledu(err);
      this.blad.set(
        p.status === 403
          ? $localize`Brak uprawnień do tej operacji.`
          : (p.detail ?? p.title ?? $localize`Operacja nie powiodła się.`),
      );
    }
  }
}

import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { problemZBledu } from '../../core/auth/problem';
import {
  FiltrTransakcji,
  ImportWyciagu,
  MapowanieCsv,
  ParserWyciagu,
  PodgladImportu,
  ProfilCsv,
  RachunekFirmy,
  TransakcjaBankowa,
  WyciagiService,
} from '../../core/wyciagi/wyciagi.service';
import { DataPipe } from '../../shared/pipes/data.pipe';
import { KwotaPipe } from '../../shared/pipes/kwota.pipe';

const MAPOWANIE_DOMYSLNE: MapowanieCsv = {
  separator: ';',
  kodowanie: 'utf-8',
  pominWierszy: 0,
  maNaglowek: true,
  formatDaty: 'yyyy-MM-dd',
  separatorDziesietny: ',',
  kolumnaDataKsiegowania: '',
  kolumnaDataOperacji: null,
  kolumnaKwota: null,
  kolumnaObciazenia: null,
  kolumnaUznania: null,
  kolumnaWaluta: null,
  kolumnaKontrahent: null,
  kolumnaIban: null,
  kolumnyTytulu: [],
  kolumnaReferencja: null,
  kolumnaSaldo: null,
};

const FORMATY_DAT = ['yyyy-MM-dd', 'dd.MM.yyyy', 'dd-MM-yyyy', 'yyyyMMdd', 'dd/MM/yyyy'];

type PoleTekstoweMapowania =
  | 'kolumnaDataKsiegowania'
  | 'kolumnaDataOperacji'
  | 'kolumnaKwota'
  | 'kolumnaObciazenia'
  | 'kolumnaUznania'
  | 'kolumnaKontrahent'
  | 'kolumnaIban'
  | 'kolumnaReferencja'
  | 'kolumnaSaldo';

const POLA_MAPOWANIA: { pole: PoleTekstoweMapowania; etykieta: string }[] = [
  { pole: 'kolumnaDataKsiegowania', etykieta: $localize`Data księgowania` },
  { pole: 'kolumnaDataOperacji', etykieta: $localize`Data operacji` },
  { pole: 'kolumnaKwota', etykieta: $localize`Kwota (ze znakiem)` },
  { pole: 'kolumnaObciazenia', etykieta: $localize`Obciążenia` },
  { pole: 'kolumnaUznania', etykieta: $localize`Uznania` },
  { pole: 'kolumnaKontrahent', etykieta: $localize`Kontrahent` },
  { pole: 'kolumnaIban', etykieta: $localize`Rachunek kontrahenta` },
  { pole: 'kolumnaReferencja', etykieta: $localize`Referencja banku` },
  { pole: 'kolumnaSaldo', etykieta: $localize`Saldo po operacji` },
];

@Component({
  selector: 'mkp-wyciagi',
  imports: [RouterLink, DataPipe, KwotaPipe, DatePipe, FormsModule, MatButtonModule, MatCardModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 i18n>Wyciągi bankowe</h1>
    <a mat-button routerLink="/wyciagi/parowanie" i18n>Dopasowanie przelewów</a>
    @if (blad()) {
      <p role="alert" class="blad" data-testid="blad">{{ blad() }}</p>
    }
    @if (komunikat()) {
      <p role="status" data-testid="komunikat">{{ komunikat() }}</p>
    }

    <mat-card>
      <mat-card-header><mat-card-title i18n>Import wyciągu</mat-card-title></mat-card-header>
      <mat-card-content class="siatka">
        <label
          ><span i18n>Rachunek firmy</span>
          <select
            data-testid="rachunek"
            [ngModel]="rachunekId()"
            (ngModelChange)="rachunekId.set($event)"
          >
            <option value="" i18n>— wybierz —</option>
            @for (r of rachunki(); track r.id) {
              <option [value]="r.id">{{ r.ibanMaskowany }} ({{ r.waluta }})</option>
            }
          </select>
        </label>
        <label
          ><span i18n>Format pliku</span>
          <select data-testid="parser" [ngModel]="parser()" (ngModelChange)="parser.set($event)">
            <option value="" i18n>Wykryj automatycznie</option>
            @for (p of parsery(); track p.kod) {
              <option [value]="p.kod">{{ p.nazwa }}</option>
            }
          </select>
        </label>
        @if (parserCsv()) {
          <label
            ><span i18n>Profil CSV</span>
            <select
              data-testid="profil"
              [ngModel]="profilId()"
              (ngModelChange)="wybierzProfil($event)"
            >
              <option value="" i18n>— wybierz —</option>
              @for (p of profile(); track p.id) {
                <option [value]="p.id">{{ p.nazwa }}</option>
              }
            </select>
          </label>
        }
        <label
          ><span i18n>Plik wyciągu</span>
          <input data-testid="plik" type="file" (change)="wybierzPlik($event)" />
        </label>
        <div class="przyciski">
          <button mat-flat-button type="button" data-testid="podglad" (click)="pokazPodglad()" i18n>
            Podgląd
          </button>
        </div>
      </mat-card-content>
    </mat-card>

    @if (parserCsv()) {
      <mat-card data-testid="edytor-profilu">
        <mat-card-header
          ><mat-card-title i18n>Mapowanie kolumn CSV</mat-card-title></mat-card-header
        >
        <mat-card-content class="siatka">
          <label
            ><span i18n>Nazwa profilu</span>
            <input
              data-testid="profil-nazwa"
              [ngModel]="nazwaProfilu()"
              (ngModelChange)="nazwaProfilu.set($event)"
            />
          </label>
          <label
            ><span i18n>Separator pól</span>
            <select [ngModel]="mapowanie().separator" (ngModelChange)="ustaw('separator', $event)">
              @for (s of separatory; track s) {
                <option [value]="s">{{ s === '	' ? 'TAB' : s }}</option>
              }
            </select>
          </label>
          <label
            ><span i18n>Format daty</span>
            <select
              [ngModel]="mapowanie().formatDaty"
              (ngModelChange)="ustaw('formatDaty', $event)"
            >
              @for (f of formatyDat; track f) {
                <option [value]="f">{{ f }}</option>
              }
            </select>
          </label>
          <label
            ><span i18n>Separator dziesiętny</span>
            <select
              [ngModel]="mapowanie().separatorDziesietny"
              (ngModelChange)="ustaw('separatorDziesietny', $event)"
            >
              <option value=",">,</option>
              <option value=".">.</option>
            </select>
          </label>
          <label
            ><span i18n>Kodowanie</span>
            <input [ngModel]="mapowanie().kodowanie" (ngModelChange)="ustaw('kodowanie', $event)" />
          </label>
          @for (p of poleMapowania; track p.pole) {
            <label
              ><span>{{ p.etykieta }}</span>
              <input
                [attr.data-testid]="'map-' + p.pole"
                [ngModel]="mapowanie()[p.pole] ?? ''"
                (ngModelChange)="ustawKolumne(p.pole, $event)"
              />
            </label>
          }
          <label
            ><span i18n>Kolumny tytułu (po przecinku)</span>
            <input
              data-testid="map-tytul"
              [ngModel]="mapowanie().kolumnyTytulu.join(',')"
              (ngModelChange)="ustawTytul($event)"
            />
          </label>
          <div class="przyciski">
            <button
              mat-stroked-button
              type="button"
              data-testid="zapisz-profil"
              (click)="zapiszProfil()"
              i18n
            >
              Zapisz profil
            </button>
          </div>
        </mat-card-content>
      </mat-card>
    }

    @if (podglad(); as p) {
      <mat-card data-testid="podglad-karta">
        <mat-card-header><mat-card-title i18n>Podgląd importu</mat-card-title></mat-card-header>
        <mat-card-content>
          <p data-testid="podglad-podsumowanie">
            {{ p.parser }} · {{ p.okresOd }} – {{ p.okresDo }} · {{ p.waluta }} ·
            <span i18n>nowych</span>: {{ p.liczbaNowych }} / <span i18n>duplikatów</span>:
            {{ p.liczbaDuplikatow }} · <span i18n>uznania</span>: {{ p.sumaUznan }} /
            <span i18n>obciążenia</span>: {{ p.sumaObciazen }}
          </p>
          @if (p.istniejacyImportId) {
            <p data-testid="juz-zaimportowany" i18n>
              Ten plik został już zaimportowany na ten rachunek.
            </p>
          }
          @for (o of p.ostrzezenia; track o) {
            <p class="ostrzezenie" data-testid="ostrzezenie">{{ o }}</p>
          }
          @if (p.ostrzezenia.length > 0) {
            <label class="wiersz"
              ><input
                type="checkbox"
                data-testid="potwierdz"
                [ngModel]="potwierdzone()"
                (ngModelChange)="potwierdzone.set($event)"
              />
              <span i18n>Rozumiem ostrzeżenia i zatwierdzam import</span></label
            >
          }
          <div
            class="przewijana"
            role="region"
            tabindex="0"
            aria-label="Podgląd transakcji"
            i18n-aria-label
          >
            <table>
              <thead>
                <tr>
                  <th i18n>Data</th>
                  <th i18n>Kwota</th>
                  <th i18n>Kontrahent</th>
                  <th i18n>Tytuł</th>
                  <th i18n>Saldo</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (t of p.transakcje; track t.lp) {
                  <tr data-testid="podglad-wiersz" [class.duplikat]="t.duplikat">
                    <td>{{ t.dataKsiegowania | data }}</td>
                    <td class="kwota">{{ t.kwota | kwota: t.waluta }}</td>
                    <td>{{ t.kontrahentNazwa ?? '' }}</td>
                    <td>{{ t.tytul ?? '' }}</td>
                    <td class="kwota">{{ t.saldoPo | kwota: t.waluta }}</td>
                    <td>{{ t.duplikat ? 'duplikat' : '' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (p.obcieto) {
            <p i18n>Lista skrócona — zatwierdzenie zaimportuje wszystkie transakcje.</p>
          }
          <div class="przyciski">
            <button
              mat-flat-button
              type="button"
              data-testid="zatwierdz"
              (click)="zatwierdz()"
              i18n
            >
              Zatwierdź import
            </button>
          </div>
        </mat-card-content>
      </mat-card>
    }

    <mat-card>
      <mat-card-header><mat-card-title i18n>Zaimportowane wyciągi</mat-card-title></mat-card-header>
      <mat-card-content>
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Zaimportowane wyciągi"
          i18n-aria-label
        >
          <table>
            <tbody>
              @for (i of importy(); track i.id) {
                <tr data-testid="import">
                  <td>{{ i.nazwaPliku }}</td>
                  <td>{{ i.okresOd }} – {{ i.okresDo }}</td>
                  <td>{{ i.liczbaTransakcji }}</td>
                  <td>{{ i.zaimportowanoO | date: 'short' }}</td>
                  <td>
                    <button mat-button type="button" (click)="wycofaj(i)" i18n>Wycofaj</button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td i18n>Brak importów.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card-content>
    </mat-card>

    <mat-card>
      <mat-card-header><mat-card-title i18n>Transakcje</mat-card-title></mat-card-header>
      <mat-card-content>
        <div class="siatka">
          <label
            ><span i18n>Rachunek</span>
            <select
              data-testid="f-rachunek"
              [ngModel]="filtr().rachunekFirmyId ?? ''"
              (ngModelChange)="filtruj('rachunekFirmyId', $event)"
            >
              <option value="" i18n>Wszystkie</option>
              @for (r of rachunki(); track r.id) {
                <option [value]="r.id">{{ r.ibanMaskowany }}</option>
              }
            </select>
          </label>
          <label
            ><span i18n>Od</span
            ><input
              type="date"
              data-testid="f-od"
              [ngModel]="filtr().dataOd ?? ''"
              (ngModelChange)="filtruj('dataOd', $event)"
          /></label>
          <label
            ><span i18n>Do</span
            ><input
              type="date"
              data-testid="f-do"
              [ngModel]="filtr().dataDo ?? ''"
              (ngModelChange)="filtruj('dataDo', $event)"
          /></label>
          <label
            ><span i18n>Kwota od</span
            ><input
              data-testid="f-kwota-od"
              [ngModel]="filtr().kwotaOd ?? ''"
              (ngModelChange)="filtruj('kwotaOd', $event)"
          /></label>
          <label
            ><span i18n>Kwota do</span
            ><input
              data-testid="f-kwota-do"
              [ngModel]="filtr().kwotaDo ?? ''"
              (ngModelChange)="filtruj('kwotaDo', $event)"
          /></label>
          <label
            ><span i18n>Kierunek</span>
            <select
              data-testid="f-kierunek"
              [ngModel]="filtr().kierunek ?? ''"
              (ngModelChange)="filtruj('kierunek', $event)"
            >
              <option value="" i18n>Wszystkie</option>
              <option value="wplyw" i18n>Wpływy</option>
              <option value="wydatek" i18n>Wydatki</option>
            </select>
          </label>
          <label
            ><span i18n>Szukaj (min. 2 znaki)</span
            ><input
              data-testid="f-q"
              [ngModel]="filtr().q ?? ''"
              (ngModelChange)="filtruj('q', $event)"
          /></label>
          <label
            ><span i18n>IBAN kontrahenta</span
            ><input
              data-testid="f-iban"
              [ngModel]="filtr().iban ?? ''"
              (ngModelChange)="filtruj('iban', $event)"
          /></label>
        </div>
        <div
          class="przewijana"
          role="region"
          tabindex="0"
          aria-label="Transakcje wyciągu"
          i18n-aria-label
        >
          <table>
            <thead>
              <tr>
                <th i18n>Data</th>
                <th i18n>Kwota</th>
                <th i18n>Kontrahent</th>
                <th i18n>IBAN</th>
                <th i18n>Tytuł</th>
                <th i18n>Saldo</th>
              </tr>
            </thead>
            <tbody>
              @for (t of transakcje(); track t.id) {
                <tr data-testid="transakcja">
                  <td>{{ t.dataKsiegowania | data }}</td>
                  <td class="kwota">{{ t.kwota | kwota: t.waluta }}</td>
                  <td>{{ t.kontrahentNazwa ?? '' }}</td>
                  <td>{{ t.kontrahentIbanMaskowany ?? '' }}</td>
                  <td>{{ t.tytul ?? '' }}</td>
                  <td class="kwota">{{ t.saldoPo | kwota: t.waluta }}</td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="6" i18n>Brak transakcji.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        @if (kursor()) {
          <button mat-button type="button" data-testid="wiecej" (click)="wiecej()" i18n>
            Więcej
          </button>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles:
    ':host { display: flex; flex-direction: column; gap: 16px; } .siatka { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px; } label { display: flex; flex-direction: column; gap: 4px; } label.wiersz { flex-direction: row; align-items: center; } table { width: 100%; border-collapse: collapse; } th, td { text-align: left; padding: 4px 8px; } .kwota { text-align: right; white-space: nowrap; } .duplikat { opacity: 0.5; } .ostrzezenie, .blad { color: var(--mat-sys-error); } .przyciski { grid-column: 1 / -1; }',
})
export class Wyciagi implements OnInit {
  private readonly api = inject(WyciagiService);

  protected readonly separatory = [';', ',', '\t', '|'];
  protected readonly formatyDat = FORMATY_DAT;
  protected readonly poleMapowania = POLA_MAPOWANIA;

  protected readonly rachunki = signal<RachunekFirmy[]>([]);
  protected readonly parsery = signal<ParserWyciagu[]>([]);
  protected readonly profile = signal<ProfilCsv[]>([]);
  protected readonly importy = signal<ImportWyciagu[]>([]);
  protected readonly transakcje = signal<TransakcjaBankowa[]>([]);
  protected readonly kursor = signal<string | null>(null);
  protected readonly filtr = signal<FiltrTransakcji>({});

  protected readonly rachunekId = signal('');
  protected readonly parser = signal('');
  protected readonly profilId = signal('');
  protected readonly nazwaProfilu = signal('');
  protected readonly mapowanie = signal<MapowanieCsv>({ ...MAPOWANIE_DOMYSLNE });
  protected readonly podglad = signal<PodgladImportu | null>(null);
  protected readonly potwierdzone = signal(false);
  protected readonly komunikat = signal('');
  protected readonly blad = signal('');
  private plik: File | null = null;

  protected parserCsv = () => this.parser() === 'csv' || this.parser() === '';

  async ngOnInit(): Promise<void> {
    await this.wykonaj(async () => {
      const [rachunki, parsery, profile] = await Promise.all([
        this.api.rachunki(),
        this.api.parsery(),
        this.api.profile(),
      ]);
      this.rachunki.set(rachunki);
      this.parsery.set(parsery);
      this.profile.set(profile);
      await this.odswiez();
    });
  }

  protected wybierzPlik(e: Event): void {
    this.plik = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.podglad.set(null);
  }

  protected wybierzProfil(id: string): void {
    this.profilId.set(id);
    const p = this.profile().find((x) => x.id === id);
    if (p) {
      this.nazwaProfilu.set(p.nazwa);
      this.mapowanie.set({ ...p.mapowanie });
    }
  }

  protected ustaw<K extends keyof MapowanieCsv>(k: K, v: MapowanieCsv[K]): void {
    this.mapowanie.update((m) => ({ ...m, [k]: v }));
  }

  protected ustawKolumne(k: PoleTekstoweMapowania, v: string): void {
    const t = v.trim();
    this.mapowanie.update((m) => ({
      ...m,
      [k]: t === '' ? (k === 'kolumnaDataKsiegowania' ? '' : null) : t,
    }));
  }

  protected ustawTytul(v: string): void {
    this.ustaw(
      'kolumnyTytulu',
      v
        .split(',')
        .map((s) => s.trim())
        .filter((s) => s !== ''),
    );
  }

  protected async zapiszProfil(): Promise<void> {
    await this.wykonaj(async () => {
      const nazwa = this.nazwaProfilu().trim();
      if (!nazwa) {
        this.blad.set($localize`Podaj nazwę profilu.`);
        return;
      }
      const zapisany = await this.api.zapiszProfil(
        nazwa,
        this.mapowanie(),
        this.profilId() || undefined,
      );
      this.profile.set(await this.api.profile());
      this.profilId.set(zapisany.id);
      this.komunikat.set($localize`Zapisano profil.`);
    });
  }

  private dane(potwierdz = false) {
    if (!this.rachunekId() || !this.plik) {
      this.blad.set($localize`Wybierz rachunek firmy i plik wyciągu.`);
      return null;
    }
    return {
      rachunekId: this.rachunekId(),
      parser: this.parser() || null,
      profilId: this.parserCsv() ? this.profilId() || null : null,
      plik: this.plik,
      potwierdzOstrzezenia: potwierdz,
    };
  }

  protected async pokazPodglad(): Promise<void> {
    await this.wykonaj(async () => {
      const d = this.dane();
      if (!d) return;
      this.potwierdzone.set(false);
      this.podglad.set(await this.api.podglad(d));
    });
  }

  protected async zatwierdz(): Promise<void> {
    await this.wykonaj(async () => {
      const d = this.dane(this.potwierdzone());
      if (!d) return;
      const w = await this.api.zatwierdz(d);
      this.podglad.set(null);
      this.komunikat.set(
        w.powtorzony
          ? $localize`Ten plik był już zaimportowany — nic nie zmieniono.`
          : $localize`Zaimportowano ${w.import.liczbaTransakcji} transakcji (pominięto duplikatów: ${w.import.liczbaPominietychDuplikatow}).`,
      );
      await this.odswiez();
    });
  }

  protected async wycofaj(i: ImportWyciagu): Promise<void> {
    await this.wykonaj(async () => {
      await this.api.wycofaj(i.id);
      await this.odswiez();
    });
  }

  protected filtruj(k: keyof FiltrTransakcji, v: string): void {
    this.filtr.update((f) => ({ ...f, [k]: v }));
    void this.wykonaj(() => this.odswiezTransakcje());
  }

  protected async wiecej(): Promise<void> {
    await this.wykonaj(async () => {
      const s = await this.api.transakcje({ ...this.filtr(), kursor: this.kursor() ?? undefined });
      this.transakcje.update((l) => [...l, ...s.items]);
      this.kursor.set(s.nextCursor);
    });
  }

  private async odswiez(): Promise<void> {
    this.importy.set((await this.api.importy()).items);
    await this.odswiezTransakcje();
  }

  private async odswiezTransakcje(): Promise<void> {
    const s = await this.api.transakcje(this.filtr());
    this.transakcje.set(s.items);
    this.kursor.set(s.nextCursor);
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

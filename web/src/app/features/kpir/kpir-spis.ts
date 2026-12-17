import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MetodaWyceny, Spis, SpisyService } from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';
import {
  PozycjaEdycji,
  SpisEdycji,
  bledyKlienta,
  doDanych,
  etykietaStatusuSpisu,
  przyczynyDoWyboru,
  pustaPozycja,
  pustySpis,
  wymaganiaMetody,
  zSpisu,
} from './spis-formularz';

const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/** Formularz spisu z natury: nagłówek, pozycje z wyceną (metody ze słownika reguł), zatwierdzenie, otwarcie i wpis do księgi. */
@Component({
  selector: 'mkp-kpir-spis',
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <h1 mat-card-title i18n>Spis z natury</h1>
        @if (spis(); as s) {
          <span class="status">{{ status() }}</span>
        }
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
        @for (e of bledyLokalne(); track e) {
          <p class="blad" role="alert">{{ e }}</p>
        }
        <form (ngSubmit)="zapisz()" class="siatka">
          <mat-form-field appearance="outline">
            <mat-label i18n>Przyczyna spisu</mat-label>
            <mat-select name="przyczyna" [(ngModel)]="f.przyczyna" [disabled]="zablokowany()">
              @for (p of przyczyny; track p.kod) {
                <mat-option [value]="p.kod">{{ p.etykieta }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Data spisu</mat-label>
            <input
              matInput
              type="date"
              name="dataSpisu"
              [(ngModel)]="f.dataSpisu"
              [disabled]="zablokowany()"
              required
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Właściciel</mat-label>
            <input
              matInput
              name="wlasciciel"
              maxlength="200"
              [(ngModel)]="f.wlasciciel"
              [disabled]="zablokowany()"
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Wskaźnik kosztów ubocznych (%)</mat-label>
            <input
              matInput
              name="wskaznik"
              inputmode="decimal"
              [(ngModel)]="f.wskaznikKosztowUbocznychProc"
              [disabled]="zablokowany()"
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Pomniejszenie (art. 22p)</mat-label>
            <input
              matInput
              name="p22p"
              inputmode="decimal"
              [(ngModel)]="f.pomniejszenieArt22p"
              [disabled]="zablokowany()"
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label i18n>Pomniejszenie (koszty nieuregulowane)</mat-label>
            <input
              matInput
              name="pnieur"
              inputmode="decimal"
              [(ngModel)]="f.pomniejszenieNieuregulowane"
              [disabled]="zablokowany()"
            />
          </mat-form-field>
          <mat-form-field appearance="outline" class="szeroko">
            <mat-label i18n>Uwagi</mat-label>
            <input
              matInput
              name="uwagi"
              maxlength="1000"
              [(ngModel)]="f.uwagi"
              [disabled]="zablokowany()"
            />
          </mat-form-field>

          <h2 class="szeroko" i18n>Pozycje</h2>
          <div
            class="przewijana szeroko"
            role="region"
            tabindex="0"
            aria-label="Pozycje spisu"
            i18n-aria-label
          >
            @for (p of f.pozycje; track $index; let i = $index) {
              <fieldset class="pozycja">
                <legend i18n>Pozycja {{ i + 1 }}</legend>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Opis</mat-label>
                  <input
                    matInput
                    [name]="'opis' + i"
                    [(ngModel)]="p.opis"
                    [disabled]="zablokowany()"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Jednostka miary</mat-label>
                  <input
                    matInput
                    [name]="'jm' + i"
                    [(ngModel)]="p.jednostkaMiary"
                    [disabled]="zablokowany()"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Ilość</mat-label>
                  <input
                    matInput
                    inputmode="decimal"
                    [name]="'ilosc' + i"
                    [(ngModel)]="p.ilosc"
                    [disabled]="zablokowany()"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Cena</mat-label>
                  <input
                    matInput
                    inputmode="decimal"
                    [name]="'cena' + i"
                    [(ngModel)]="p.cena"
                    [disabled]="zablokowany()"
                  />
                </mat-form-field>
                <mat-form-field appearance="outline">
                  <mat-label i18n>Metoda wyceny</mat-label>
                  <mat-select
                    [name]="'metoda' + i"
                    [(ngModel)]="p.metodaWyceny"
                    [disabled]="zablokowany()"
                  >
                    <mat-option value="" i18n>Bez wyceny szczególnej</mat-option>
                    @for (m of metody(); track m.kod) {
                      <mat-option [value]="m.kod">{{ m.etykieta }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
                @if (wymaga(p).cenaZakupu) {
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Cena zakupu</mat-label>
                    <input
                      matInput
                      inputmode="decimal"
                      [name]="'zakup' + i"
                      [(ngModel)]="p.cenaZakupu"
                      [disabled]="zablokowany()"
                    />
                  </mat-form-field>
                }
                @if (wymaga(p).kosztMaterialow) {
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Koszt materiałów</mat-label>
                    <input
                      matInput
                      inputmode="decimal"
                      [name]="'koszt' + i"
                      [(ngModel)]="p.kosztMaterialow"
                      [disabled]="zablokowany()"
                    />
                  </mat-form-field>
                }
                <mat-checkbox
                  [name]="'obcy' + i"
                  [(ngModel)]="p.obcy"
                  [disabled]="zablokowany()"
                  i18n
                  >Towar obcy</mat-checkbox
                >
                @if (p.obcy) {
                  <mat-form-field appearance="outline">
                    <mat-label i18n>Właściciel towaru</mat-label>
                    <input
                      matInput
                      [name]="'wl' + i"
                      [(ngModel)]="p.wlasciciel"
                      [disabled]="zablokowany()"
                    />
                  </mat-form-field>
                }
                <mat-checkbox
                  [name]="'poza' + i"
                  [(ngModel)]="p.pozaZakladem"
                  [disabled]="zablokowany()"
                  i18n
                  >Poza zakładem</mat-checkbox
                >
                @if (!zablokowany()) {
                  <button mat-button type="button" (click)="usunPozycje(i)" i18n>
                    Usuń pozycję
                  </button>
                }
              </fieldset>
            }
          </div>
          @if (!zablokowany()) {
            <button mat-stroked-button type="button" class="szeroko" (click)="dodajPozycje()" i18n>
              Dodaj pozycję
            </button>
          }

          @if (spis(); as s) {
            <p class="szeroko">
              <ng-container i18n>Wartość pozycji:</ng-container> {{ s.wartoscPozycji }},
              <ng-container i18n>wartość spisu:</ng-container> <strong>{{ s.wartoscSpisu }}</strong>
            </p>
            <p class="szeroko">{{ s.klauzula }}</p>
            @if (s.dataZakonczenia) {
              <p class="szeroko">
                <ng-container i18n>Zakończono:</ng-container> {{ s.dataZakonczenia }},
                <ng-container i18n>wyceniono:</ng-container> {{ s.dataWyceny }}
              </p>
            }
          }

          <div class="przyciski szeroko">
            @if (!zablokowany()) {
              <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Zapisz</button>
            }
            @if (spis(); as s) {
              @if (s.status === 'Roboczy') {
                <button
                  mat-stroked-button
                  type="button"
                  [disabled]="trwa()"
                  (click)="pokazZatwierdzenie.set(true)"
                  i18n
                >
                  Zatwierdź…
                </button>
                <button mat-button type="button" [disabled]="trwa()" (click)="usun()" i18n>
                  Usuń spis
                </button>
              } @else {
                <button
                  mat-stroked-button
                  type="button"
                  [disabled]="trwa()"
                  (click)="otworz()"
                  i18n
                >
                  Otwórz ponownie
                </button>
                @if (!s.wpisKpirId) {
                  <button
                    mat-stroked-button
                    type="button"
                    [disabled]="trwa()"
                    (click)="wpisz()"
                    i18n
                  >
                    Wpisz do księgi
                  </button>
                } @else {
                  <a mat-button [routerLink]="['/kpir/zapis', s.wpisKpirId]" i18n
                    >Zapis w księdze</a
                  >
                }
              }
            }
            <a mat-button routerLink="/kpir/spisy" i18n>Wróć do listy</a>
          </div>
        </form>

        @if (pokazZatwierdzenie()) {
          <form class="siatka zatwierdzenie" (ngSubmit)="zatwierdz()">
            <mat-form-field appearance="outline">
              <mat-label i18n>Data zakończenia spisu</mat-label>
              <input matInput type="date" name="dz" [(ngModel)]="dataZakonczenia" required />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Data wyceny</mat-label>
              <input matInput type="date" name="dw" [(ngModel)]="dataWyceny" required />
            </mat-form-field>
            <button
              mat-flat-button
              type="submit"
              [disabled]="trwa() || !dataZakonczenia || !dataWyceny"
              i18n
            >
              Zatwierdź spis
            </button>
            <button mat-button type="button" (click)="pokazZatwierdzenie.set(false)" i18n>
              Anuluj
            </button>
          </form>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .siatka {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: flex-start;
    }
    .szeroko {
      flex-basis: 100%;
    }
    .pozycja {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin-bottom: 8px;
      border: 1px solid var(--mat-sys-outline-variant);
    }
    .przyciski {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
    }
    .blad {
      color: var(--mat-sys-error);
    }
    .status {
      margin-left: 12px;
    }
  `,
})
export class KpirSpis implements OnInit {
  private readonly api = inject(SpisyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected readonly przyczyny = przyczynyDoWyboru();
  protected f: SpisEdycji = pustySpis(dzisiaj());
  protected dataZakonczenia = dzisiaj();
  protected dataWyceny = dzisiaj();
  protected readonly spis = signal<Spis | null>(null);
  protected readonly metody = signal<MetodaWyceny[]>([]);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bledyLokalne = signal<string[]>([]);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);
  protected readonly pokazZatwierdzenie = signal(false);

  async ngOnInit(): Promise<void> {
    try {
      this.metody.set(await this.api.metodyWyceny());
      const id = this.route.snapshot.paramMap.get('id');
      if (id) {
        this.ustaw(await this.api.pobierz(id));
      }
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected zablokowany(): boolean {
    return this.spis()?.status === 'Zatwierdzony';
  }

  protected status(): string {
    return etykietaStatusuSpisu(this.spis()?.status ?? 'Roboczy');
  }

  protected wymaga(p: PozycjaEdycji) {
    return wymaganiaMetody(this.metody(), p.metodaWyceny);
  }

  protected dodajPozycje(): void {
    this.f.pozycje = [...this.f.pozycje, pustaPozycja()];
  }

  protected usunPozycje(i: number): void {
    this.f.pozycje = this.f.pozycje.filter((_, n) => n !== i);
  }

  protected async zapisz(): Promise<void> {
    const lokalne = bledyKlienta(this.f);
    this.bledyLokalne.set(lokalne);
    if (lokalne.length > 0) {
      return;
    }
    const aktualny = this.spis();
    await this.wykonaj(async () => {
      const dane = doDanych(this.f);
      if (aktualny) {
        this.ustaw(await this.api.zmien(aktualny.id, dane));
      } else {
        const nowy = await this.api.utworz(dane);
        await this.router.navigate(['/kpir/spisy', nowy.id]);
        return;
      }
      this.komunikat.set($localize`Spis zapisany.`);
    });
  }

  protected async zatwierdz(): Promise<void> {
    const s = this.spis();
    if (!s) {
      return;
    }
    await this.wykonaj(async () => {
      this.ustaw(await this.api.zatwierdz(s.id, this.dataZakonczenia, this.dataWyceny));
      this.pokazZatwierdzenie.set(false);
      this.komunikat.set($localize`Spis zatwierdzony.`);
    });
  }

  protected async otworz(): Promise<void> {
    const s = this.spis();
    if (s && (await this.potwierdzenie.zapytaj($localize`Otworzyć zatwierdzony spis do edycji`))) {
      await this.wykonaj(async () => {
        this.ustaw(await this.api.otworz(s.id));
        this.komunikat.set($localize`Spis otwarty do edycji.`);
      });
    }
  }

  protected async wpisz(): Promise<void> {
    const s = this.spis();
    if (
      s &&
      (await this.potwierdzenie.zapytaj($localize`Wpisać wartość spisu do księgi (bufor)`))
    ) {
      await this.wykonaj(async () => {
        await this.api.wpiszDoKsiegi(s.id);
        this.ustaw(await this.api.pobierz(s.id));
        this.komunikat.set($localize`Wartość spisu wpisana do bufora księgi.`);
      });
    }
  }

  protected async usun(): Promise<void> {
    const s = this.spis();
    if (s && (await this.potwierdzenie.zapytaj($localize`Usunąć spis`))) {
      await this.wykonaj(async () => {
        await this.api.usun(s.id);
        await this.router.navigate(['/kpir/spisy']);
      });
    }
  }

  private ustaw(s: Spis): void {
    this.spis.set(s);
    this.f = zSpisu(s);
  }

  private async wykonaj(operacja: () => Promise<void>): Promise<void> {
    this.trwa.set(true);
    this.blad.set(null);
    this.komunikat.set(null);
    try {
      await operacja();
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    } finally {
      this.trwa.set(false);
    }
  }
}

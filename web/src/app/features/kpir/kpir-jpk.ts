import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  CelZlozenia,
  JpkService,
  PlikJpk,
  StatusPlikuJpk,
  WynikWalidacji,
  ZlecenieJpk,
} from '../../core/kpir/jpk.service';
import { czyPoprawnaLiczba, liczbaJakoTekst } from '../../core/kpir/spisy.service';
import { BladZSerwera, mapujProblem } from '../../core/ui-engine/engine';
import { Potwierdzenie } from '../../shared/ui/potwierdzenie-dialog';

export interface FormularzJpk {
  cel: CelZlozenia;
  rok: number;
  zakresDat: boolean;
  dataOd: string;
  dataDo: string;
  imie: string;
  nazwisko: string;
  dataUrodzenia: string;
  kodUrzedu: string;
  kasowyPit: boolean;
  natura: string;
}

export function etykietaStatusuJpk(status: StatusPlikuJpk): string {
  switch (status) {
    case 'Wygenerowany':
      return $localize`Wygenerowany`;
    case 'Zatwierdzony':
      return $localize`Zatwierdzony`;
    case 'Wyslany':
      return $localize`Wysłany`;
    case 'Zastapiony':
      return $localize`Zastąpiony`;
    default:
      return status;
  }
}

export function etykietaCelu(cel: number): string {
  switch (cel) {
    case 0:
      return $localize`Na żądanie`;
    case 1:
      return $localize`Złożenie`;
    case 2:
      return $localize`Korekta`;
    default:
      return String(cel);
  }
}

/** Buduje zlecenie generowania: zakres dat tylko dla pliku „na żądanie”; dane podatnika pomijane, gdy wszystkie puste. */
export function zlecenieZFormularza(f: FormularzJpk): ZlecenieJpk {
  const t = (v: string): string | null => (v.trim() === '' ? null : v.trim());
  const naZadanieZakres = f.cel === 0 && f.zakresDat;
  const podatnik = {
    imiePierwsze: t(f.imie),
    nazwisko: t(f.nazwisko),
    dataUrodzenia: t(f.dataUrodzenia),
    kodUrzedu: t(f.kodUrzedu),
    kasowyPit: f.kasowyPit,
  };
  const pustyPodatnik =
    !podatnik.imiePierwsze &&
    !podatnik.nazwisko &&
    !podatnik.dataUrodzenia &&
    !podatnik.kodUrzedu &&
    !podatnik.kasowyPit;
  return {
    celZlozenia: f.cel,
    rok: naZadanieZakres ? null : f.rok,
    dataOd: naZadanieZakres ? t(f.dataOd) : null,
    dataDo: naZadanieZakres ? t(f.dataDo) : null,
    podatnik: pustyPodatnik ? null : podatnik,
    wynagrodzeniaWNaturze: liczbaJakoTekst(f.natura),
  };
}

export function bledyFormularzaJpk(f: FormularzJpk): string[] {
  const b: string[] = [];
  if (f.cel === 0 && f.zakresDat) {
    if (!f.dataOd || !f.dataDo) {
      b.push($localize`Podaj daty początku i końca okresu.`);
    } else if (f.dataOd > f.dataDo) {
      b.push($localize`Data początku okresu nie może być późniejsza niż data końca.`);
    } else if (f.dataOd.slice(0, 4) !== f.dataDo.slice(0, 4)) {
      b.push($localize`Okres musi mieścić się w jednym roku.`);
    }
  } else if (!f.rok || f.rok < 2000) {
    b.push($localize`Podaj rok.`);
  }
  if (f.kodUrzedu.trim() !== '' && !/^\d{4}$/.test(f.kodUrzedu.trim())) {
    b.push($localize`Kod urzędu skarbowego składa się z 4 cyfr.`);
  }
  if (!czyPoprawnaLiczba(f.natura)) {
    b.push($localize`Wynagrodzenia w naturze muszą być liczbą.`);
  }
  return b;
}

const dzisiaj = (): string => new Date().toISOString().slice(0, 10);

/** JPK_PKPIR: generowanie (roczny / na żądanie), lista plików z ostrzeżeniami, walidacja XSD, pobranie, zatwierdzenie i oznaczenie wysłania. */
@Component({
  selector: 'mkp-kpir-jpk',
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
      <mat-card-header><h1 mat-card-title i18n>JPK_PKPIR</h1></mat-card-header>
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

        <h2 i18n>Generowanie pliku</h2>
        <form class="siatka" (ngSubmit)="generuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Cel złożenia</mat-label>
            <mat-select name="cel" [(ngModel)]="f.cel">
              <mat-option [value]="1" i18n>Złożenie (roczny)</mat-option>
              <mat-option [value]="2" i18n>Korekta (roczny)</mat-option>
              <mat-option [value]="0" i18n>Na żądanie</mat-option>
            </mat-select>
          </mat-form-field>
          @if (f.cel === 0) {
            <mat-checkbox name="zakres" [(ngModel)]="f.zakresDat" i18n
              >Okres niepełny (zakres dat)</mat-checkbox
            >
          }
          @if (f.cel === 0 && f.zakresDat) {
            <mat-form-field appearance="outline">
              <mat-label i18n>Data od</mat-label>
              <input matInput type="date" name="od" [(ngModel)]="f.dataOd" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Data do</mat-label>
              <input matInput type="date" name="do" [(ngModel)]="f.dataDo" />
            </mat-form-field>
          } @else {
            <mat-form-field appearance="outline">
              <mat-label i18n>Rok</mat-label>
              <input matInput type="number" name="rok" min="2000" max="2200" [(ngModel)]="f.rok" />
            </mat-form-field>
          }
          <mat-form-field appearance="outline">
            <mat-label i18n>Wynagrodzenia w naturze</mat-label>
            <input matInput name="natura" inputmode="decimal" [(ngModel)]="f.natura" />
          </mat-form-field>
          <fieldset class="szeroko siatka">
            <legend i18n>Dane podatnika</legend>
            <mat-form-field appearance="outline">
              <mat-label i18n>Imię</mat-label>
              <input matInput name="imie" maxlength="100" [(ngModel)]="f.imie" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Nazwisko</mat-label>
              <input matInput name="nazwisko" maxlength="100" [(ngModel)]="f.nazwisko" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Data urodzenia</mat-label>
              <input matInput type="date" name="urodzenie" [(ngModel)]="f.dataUrodzenia" />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label i18n>Kod urzędu skarbowego</mat-label>
              <input
                matInput
                name="urzad"
                maxlength="4"
                inputmode="numeric"
                [(ngModel)]="f.kodUrzedu"
              />
            </mat-form-field>
            <mat-checkbox name="kasowy" [(ngModel)]="f.kasowyPit" i18n
              >Metoda kasowa (PIT)</mat-checkbox
            >
          </fieldset>
          <button mat-flat-button type="submit" [disabled]="trwa()" i18n>Generuj</button>
        </form>

        @if (ostrzezeniaGenerowania().length > 0) {
          <h3 i18n>Ostrzeżenia generowania</h3>
          <ul>
            @for (o of ostrzezeniaGenerowania(); track o) {
              <li>{{ o }}</li>
            }
          </ul>
        }

        <h2 i18n>Pliki</h2>
        <form class="siatka" (ngSubmit)="zaladuj()">
          <mat-form-field appearance="outline">
            <mat-label i18n>Rok</mat-label>
            <input matInput type="number" name="filtrRok" [(ngModel)]="filtrRok" />
          </mat-form-field>
          <button mat-stroked-button type="submit" i18n>Pokaż</button>
        </form>
        <div class="przewijana" role="region" tabindex="0" aria-label="Pliki JPK" i18n-aria-label>
          <table>
            <caption class="sr-only" i18n>
              Pliki JPK_PKPIR
            </caption>
            <thead>
              <tr>
                <th scope="col" i18n>Okres</th>
                <th scope="col" i18n>Cel</th>
                <th scope="col" i18n>Status</th>
                <th scope="col" i18n>Wiersze</th>
                <th scope="col" i18n>Przychody</th>
                <th scope="col" i18n>Wygenerowano</th>
                <th scope="col" i18n>Operacje</th>
              </tr>
            </thead>
            <tbody>
              @for (p of pliki(); track p.id) {
                <tr>
                  <td>{{ p.dataOd }} – {{ p.dataDo }}</td>
                  <td>{{ cel(p) }}</td>
                  <td>{{ status(p) }}</td>
                  <td>{{ p.liczbaWierszy }}</td>
                  <td>{{ p.sumaPrzychodow }}</td>
                  <td>{{ p.wygenerowanoO }}</td>
                  <td class="operacje">
                    <button mat-button type="button" [disabled]="trwa()" (click)="waliduj(p)" i18n>
                      Waliduj XSD
                    </button>
                    <button mat-button type="button" [disabled]="trwa()" (click)="pobierz(p)" i18n>
                      Pobierz XML
                    </button>
                    @if (p.status === 'Wygenerowany') {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="zatwierdz(p)"
                        i18n
                      >
                        Zatwierdź
                      </button>
                    }
                    @if (p.status === 'Zatwierdzony') {
                      <button
                        mat-button
                        type="button"
                        [disabled]="trwa()"
                        (click)="wysylany.set(p.id)"
                        i18n
                      >
                        Oznacz jako wysłany…
                      </button>
                    }
                  </td>
                </tr>
                @if (p.ostrzezenia.length > 0) {
                  <tr>
                    <td colspan="7">
                      <ul class="ostrzezenia">
                        @for (o of p.ostrzezenia; track o) {
                          <li>{{ o }}</li>
                        }
                      </ul>
                    </td>
                  </tr>
                }
                @if (walidacja(); as w) {
                  @if (w.id === p.id) {
                    <tr>
                      <td colspan="7" role="status">
                        @if (w.poprawny && w.skrotZgodny) {
                          <ng-container i18n
                            >Plik zgodny ze schematem XSD, skrót zgodny z archiwum.</ng-container
                          >
                        } @else {
                          @if (!w.skrotZgodny) {
                            <p class="blad" i18n>Skrót pliku różni się od zapisanego w archiwum.</p>
                          }
                          <ul>
                            @for (e of w.bledy; track $index) {
                              <li class="blad">
                                {{ e.linia }}:{{ e.pozycja }} — {{ e.komunikat }}
                              </li>
                            }
                          </ul>
                        }
                      </td>
                    </tr>
                  }
                }
                @if (wysylany() === p.id) {
                  <tr>
                    <td colspan="7">
                      <form class="siatka" (ngSubmit)="oznaczWyslany(p)">
                        <mat-form-field appearance="outline">
                          <mat-label i18n>Data wysłania</mat-label>
                          <input
                            matInput
                            type="date"
                            name="dataWysl"
                            [(ngModel)]="dataWyslania"
                            required
                          />
                        </mat-form-field>
                        <mat-form-field appearance="outline">
                          <mat-label i18n>Numer referencyjny</mat-label>
                          <input
                            matInput
                            name="numerRef"
                            maxlength="100"
                            [(ngModel)]="numerReferencyjny"
                          />
                        </mat-form-field>
                        <button
                          mat-flat-button
                          type="submit"
                          [disabled]="trwa() || !dataWyslania"
                          i18n
                        >
                          Oznacz jako wysłany
                        </button>
                        <button mat-button type="button" (click)="wysylany.set(null)" i18n>
                          Anuluj
                        </button>
                      </form>
                    </td>
                  </tr>
                }
              } @empty {
                <tr>
                  <td colspan="7" i18n>Brak plików.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <a mat-button routerLink="/kpir/rok" i18n>Dochód roczny i zamknięcie roku</a>
        <a mat-button routerLink="/kpir" i18n>Wróć do księgi</a>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .siatka {
      display: flex;
      flex-wrap: wrap;
      gap: 8px 16px;
      align-items: flex-start;
      border: 0;
      padding: 0;
    }
    .szeroko {
      flex-basis: 100%;
    }
    td,
    th {
      text-align: left;
      padding: 4px 8px;
    }
    .blad {
      color: var(--mat-sys-error);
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
export class KpirJpk implements OnInit {
  private readonly api = inject(JpkService);
  private readonly potwierdzenie = inject(Potwierdzenie);

  protected f: FormularzJpk = {
    cel: 1,
    rok: new Date().getFullYear() - 1,
    zakresDat: false,
    dataOd: '',
    dataDo: '',
    imie: '',
    nazwisko: '',
    dataUrodzenia: '',
    kodUrzedu: '',
    kasowyPit: false,
    natura: '',
  };
  protected filtrRok: number | null = null;
  protected dataWyslania = dzisiaj();
  protected numerReferencyjny = '';
  protected readonly pliki = signal<PlikJpk[]>([]);
  protected readonly ostrzezeniaGenerowania = signal<string[]>([]);
  protected readonly walidacja = signal<WynikWalidacji | null>(null);
  protected readonly wysylany = signal<string | null>(null);
  protected readonly blad = signal<BladZSerwera | null>(null);
  protected readonly bledyLokalne = signal<string[]>([]);
  protected readonly komunikat = signal<string | null>(null);
  protected readonly trwa = signal(false);

  async ngOnInit(): Promise<void> {
    await this.zaladuj();
  }

  protected status(p: PlikJpk): string {
    return etykietaStatusuJpk(p.status);
  }

  protected cel(p: PlikJpk): string {
    return etykietaCelu(p.celZlozenia);
  }

  protected async zaladuj(): Promise<void> {
    this.blad.set(null);
    try {
      this.pliki.set(await this.api.lista(this.filtrRok));
    } catch (err) {
      this.blad.set(mapujProblem(err, []));
    }
  }

  protected async generuj(): Promise<void> {
    const lokalne = bledyFormularzaJpk(this.f);
    this.bledyLokalne.set(lokalne);
    if (lokalne.length > 0) {
      return;
    }
    await this.wykonaj(async () => {
      const wynik = await this.api.generuj(zlecenieZFormularza(this.f));
      this.ostrzezeniaGenerowania.set(wynik.ostrzezenia);
      this.komunikat.set($localize`Plik JPK wygenerowany i zapisany w archiwum.`);
      this.pliki.set(await this.api.lista(this.filtrRok));
    });
  }

  protected async waliduj(p: PlikJpk): Promise<void> {
    await this.wykonaj(async () => this.walidacja.set(await this.api.waliduj(p.id)));
  }

  protected async pobierz(p: PlikJpk): Promise<void> {
    await this.wykonaj(async () => {
      const plik = await this.api.pobierzTresc(p.id);
      this.zapiszPlik(plik.blob, plik.nazwa);
    });
  }

  protected async zatwierdz(p: PlikJpk): Promise<void> {
    if (
      await this.potwierdzenie.zapytaj($localize`Zatwierdzić plik JPK ${p.dataOd} – ${p.dataDo}`)
    ) {
      await this.wykonaj(async () => {
        await this.api.zatwierdz(p.id);
        this.komunikat.set($localize`Plik zatwierdzony.`);
        this.pliki.set(await this.api.lista(this.filtrRok));
      });
    }
  }

  protected async oznaczWyslany(p: PlikJpk): Promise<void> {
    if (
      await this.potwierdzenie.zapytaj(
        $localize`Oznaczyć plik jako wysłany (zablokuje miesiące księgi objęte plikiem)`,
      )
    ) {
      await this.wykonaj(async () => {
        await this.api.oznaczWyslany(p.id, this.dataWyslania, tekstLubNull(this.numerReferencyjny));
        this.wysylany.set(null);
        this.komunikat.set($localize`Plik oznaczony jako wysłany.`);
        this.pliki.set(await this.api.lista(this.filtrRok));
      });
    }
  }

  /** Pobranie pliku przez tymczasowy odnośnik (wydzielone, by testy mogły je podmienić). */
  protected zapiszPlik(blob: Blob, nazwa: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = nazwa;
    a.click();
    URL.revokeObjectURL(url);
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

function tekstLubNull(v: string): string | null {
  return v.trim() === '' ? null : v.trim();
}
